using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // unseenskipwalk (docs/893 §2, default off, NPCs only; rules in UnseenSkipWalkCore.cs).
    //
    // The trip shortcuts (gohome, visit, visitlot, gotolot, gotocommunity) place an unseen townie on its destination lot
    // before EA's Run plans anything, but only when their own gates pass (far enough away, no loop guard, a spot at the first
    // try, their switch on). A trip they leave to EA is planned in full, and for an NPC that cannot reach the lot (a stranded
    // start, a door lane, a lot with no way in) EA's Run plans again and again: GoHome up to 5 plans a run, the visits 2-3, and
    // the Sim's autonomy picks the trip again. The logs of 1,303 runs hold ~108,000 such NPC failures, ~80,000 for Sims
    // nobody could see (docs/893 §1).
    //
    // With the switch on, the first failed Route.Plan of such a trip ends the search: the Sim is placed on outdoor ground of
    // the lot (SafeSpot: EA's FindGoodLocation near the lot's entry point, then EA's own "can walk off this spot" check) and
    // the same Route is planned once more from there (the unseen teleport's way, UfTeleport). EA's Run goes on with that
    // answer through its own code: a plan that succeeds is walked (a few metres on the lot) and the interaction ends through
    // EA's success path; one that still fails leaves the Sim on the lot, where GoHome.Run succeeds by its own
    // `Actor.LotCurrent == Target` test and the visits' next step (Lot.PlanToLotEx) starts on the lot.
    //
    // Never: a household or selected Sim (IsPlayerSim first, true on any doubt), a Sim that is seen (UfWhy != 0) or not
    // standing on foot, a Sim with followers or carrying a child, a pet, the active household's lot, the camera's lot, a lot
    // or a spot in view, an apartment shell, a moving houseboat, a resort or diving lot, a room (so never a locked room or a
    // crib's), a pool, a tomb or hidden room, a spot another Sim stands on. Any of them = EA's failed plan stands, as today.
    //
    // The check runs at the end of RouteBackoffHook.PlanHook (no swap of its own) and only when the tuning was on at load
    // (ApplyUnseenSkipWalk, from ApplyTuned); the switch is read again per failed plan, so an A/B arm can turn it off.
    // Counters 6966-6977 (UnseenSkipWalkCore.kC*). Check: UnseenSkipWalkCheck.
    //
    // uswcascade (docs/893 §7, default off, armed at load only with unseenskipwalk and only when the Lot.PlanRouteIntoLot
    // hook of EaBugs500.cs is in): EA's PlanRouteIntoLot plans up to four times on one Route (cached entry spot, door spot,
    // mailbox, PlanToLotEx), and the pass above acted on the first failed step, so a Sim whose mailbox plan would have
    // walked was placed (review 12-11 r7 F2). With the switch on, a failed step inside that call is left to EA's next step
    // and the decision is made once when the call returns with EA's last step failed too; a start-side failure (no start,
    // start object without slots) fails every later step from the same start, so it still decides at once and spares them.
    // Counters 9540-9547 (UnseenSkipWalkCore.kCc*).
    public static partial class Fixes
    {
        const int kUswSlot = 6966, kUswLogMax = 200, kUswMaxSims = 512;
        const float kUswSimClearM = 0.75f;

        static bool sUswInstalled, sUswCascadeArmed;
        static int sUswLogged;
        static FieldInfo sUswVclFollowers, sUswVlFollowers;
        // tasks inside our own plan from the new spot (the plan may sleep on its route job: per task, not one static)
        static readonly Dictionary<ulong, bool> sUswTasks = new Dictionary<ulong, bool>();
        // SimDescriptionId -> sim tick of the last placement (the loop guard)
        static readonly Dictionary<ulong, long> sUswLast = new Dictionary<ulong, long>();
        static readonly long kUswLoopTicks = SimClock.ConvertToTicks(10f, TimeUnit.Minutes);
        // uswcascade: tasks inside Lot.PlanRouteIntoLot -> a step of it failed and was left to EA's next step
        static readonly Dictionary<ulong, bool> sUswCascade = new Dictionary<ulong, bool>();

        static void ApplyUnseenSkipWalk()
        {
            // called from ApplyTuned: the package tuning is set there. Default off: nothing is armed.
            if (sUswInstalled || !Instantiator.kUnseenSkipWalk) return;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            sUswVclFollowers = typeof(VisitCommunityLot).GetField("mFollowers", f);
            sUswVlFollowers = typeof(VisitLot).GetField("mFollowers", f);
            World.OnWorldQuitEventHandler += delegate { sUswTasks.Clear(); sUswLast.Clear(); sUswCascade.Clear(); };
            sUswInstalled = true;
            // uswcascade needs the PlanRouteIntoLot hook (installed by ApplyEaBugs500 from Apply, before this)
            sUswCascadeArmed = Instantiator.kUswCascade && sE5LotEntryHooked;
            AppliedLog().Add("unseenskipwalk: armed in Route.Plan's hook (follower fields " + (sUswVclFollowers != null ? "ok" : "VisitCommunityLot missing")
                + ", " + (sUswVlFollowers != null ? "ok" : "VisitLot missing") + "); uswcascade " + (sUswCascadeArmed ? "armed" : Instantiator.kUswCascade ? "NOT armed (no PlanRouteIntoLot hook)" : "off"));
        }

        // The lot a lot-travel interaction goes to, null when ii is none of them. followers: Sims it takes along, -1 = unknown.
        static Lot UswTravelLot(InteractionInstance ii, out int followers, out bool goHome)
        {
            followers = 0; goHome = false;
            if (ii == null) return null;
            List<Sim> l = null;
            bool known = true;
            GoHome gh = ii as GoHome;
            if (gh != null) { goHome = true; l = gh.SimFollowers; }
            else if (ii is VisitCommunityLot) { known = sUswVclFollowers != null; if (known) l = sUswVclFollowers.GetValue(ii) as List<Sim>; }
            else if (ii is VisitLot) { known = sUswVlFollowers != null; if (known) l = sUswVlFollowers.GetValue(ii) as List<Sim>; }
            else if (ii is GoToLot) l = ((GoToLot)ii).Followers;
            else if (!(ii is GoToCommunityLot)) return null;
            followers = !known ? -1 : l == null ? 0 : l.Count;
            return ii.Target as Lot;
        }

        static bool UswLotKind(Lot lot)
        {
            if (lot.IsWorldLot || lot == Household.ActiveHouseholdLot || !HouseboatOk(lot) || lot.BuildableShells.Length > 0) return false;
            return lot.CommercialLotSubType != CommercialLotSubType.kEP10_Resort && lot.CommercialLotSubType != CommercialLotSubType.kEP10_Diving;
        }

        static bool UswSimAt(Vector3 pos, Sim self)
        {
            Sim[] near = Sims3.Gameplay.Queries.GetObjects<Sim>(pos, kUswSimClearM);
            if (near == null) return false;
            for (int i = 0; i < near.Length; i++)
                if (near[i] != null && !ReferenceEquals(near[i], self) && !near[i].HasBeenDestroyed) return true;
            return false;
        }

        // the Sim half of the case, asked again after the spot search (it may yield)
        static bool UswSimUnseen(Sim sim) { return UfWhy(sim) == UnseenSkipWalkCore.kWhyUnseen && TownieUnseen(sim, null); }

        static void UswLog(string s)
        {
            if (sUswLogged >= kUswLogMax) return;
            sUswLogged++;
            DiagLine("unseenskipwalk: " + s);
        }

        // The case and the move of the pass (both sites: Route.Plan's hook, the end of PlanRouteIntoLot): true = placed.
        static bool UswPlaceFor(Route route, RoutePlanResult failed)
        {
            int[] c = PatchCounters();
            try
            {
                IScriptProxy proxy = route.Follower;
                Sim sim = proxy != null ? proxy.Target as Sim : null;
                if (sim == null || IsPlayerSim(sim)) return false;  // household rule first (PlayerSims.cs: true on any doubt)
                if (!ShortcutOn("unseenskipwalk")) return false;
                if (!GameStates.IsLiveState || GameStates.IsTravelling || GameStates.IsWorldShuttingDown) return false;
                UnseenSkipWalkCore.Case k = new UnseenSkipWalkCore.Case();
                k.Failed = failed.mType != RoutePlanResultType.Succeeded;
                k.Npc = true;
                k.OwnTask = Simulator.CurrentTask == sim.ObjectId;
                k.Nested = sUswTasks.Count > 0 && sUswTasks.ContainsKey(Simulator.CurrentTask.Value);
                if (!k.Failed || !k.OwnTask || k.Nested) return false;
                InteractionInstance ii = sim.CurrentInteraction;
                bool goHome;
                Lot lot = UswTravelLot(ii, out k.Followers, out goHome);
                k.Travel = lot != null && (!goHome || sim.LotHome == lot);
                if (!k.Travel) return false;
                SimDescription sd = sim.SimDescription;
                ulong id = sd.SimDescriptionId;
                long now = SimClock.CurrentTicks, last;
                k.Why = UfWhy(sim);
                k.Standing = k.Why == UnseenSkipWalkCore.kWhyUnseen && TownieUnseen(sim, null);
                k.Plain = sd.IsHuman && sd.ChildOrAbove && sim.CarryingChildPosture == null;
                k.HorseLater = goHome && sim.Household != null && sim.Household.Pets.Count > 0;
                k.LotKind = UswLotKind(lot);
                k.OnLot = sim.LotCurrent == lot;
                Vector3 goal = route.GetApproximateOriginalDestination(), lp = lot.Position;
                bool goalValid = goal != Vector3.Origin && goal != Vector3.Invalid;
                float dx = goal.x - lp.x, dz = goal.z - lp.z;
                Lot goalLot = goalValid ? LotManager.GetLotAtPoint(goal) : null;
                k.GoalOnLot = UnseenSkipWalkCore.GoalOnLot(goalValid, goalLot == lot, goalLot == null || goalLot.IsWorldLot, (float)Math.Sqrt(dx * dx + dz * dz));
                k.LotUnseen = k.LotKind && !UfLotSeen(lot) && FarFromViewers(lp);
                k.Loop = UnseenSkipWalkCore.Loop(sUswLast.TryGetValue(id, out last), last, now, kUswLoopTicks);
                int d = UnseenSkipWalkCore.Decide(k);
                if (d == UnseenSkipWalkCore.kNone) return false;
                c[kUswSlot + UnseenSkipWalkCore.kCCases]++;
                if (d != UnseenSkipWalkCore.kGo) { c[kUswSlot + UnseenSkipWalkCore.DecideCounter(d)]++; return false; }

                Vector3 pos, fwd;
                UnseenSkipWalkCore.SpotCase s = new UnseenSkipWalkCore.SpotCase();
                s.Found = SafeSpot(sim, lot, lot.EntryPoint(), out pos, out fwd, "unseenskipwalk", true);
                if (s.Found)
                {
                    // SafeSpot may have yielded: the whole case again, right before the move
                    s.StillCase = !sim.HasBeenDestroyed && !IsPlayerSim(sim) && ReferenceEquals(sim.CurrentInteraction, ii) && sim.LotCurrent != lot
                        && UswSimUnseen(sim) && sim.CarryingChildPosture == null && UswLotKind(lot) && !UfLotSeen(lot);
                    s.OnLot = LotManager.GetLotAtPoint(pos) == lot;
                    s.Ground = UfOutdoorGround(pos);
                    s.Water = BelowGroundOutdoors(pos);
                    s.Hidden = TombRoomManager.IsPointInATombOrHiddenRoom(pos);
                    s.SimThere = UswSimAt(pos, sim);
                    s.Unseen = UfGoalUnseen(pos);
                }
                int sp = UnseenSkipWalkCore.Spot(s);
                if (sp != UnseenSkipWalkCore.kSpotOk) { c[kUswSlot + UnseenSkipWalkCore.SpotCounter(sp)]++; return false; }

                if (sUswLast.Count >= kUswMaxSims) sUswLast.Clear();
                sUswLast[id] = now;
                string from = sim.LotCurrent != null && !sim.LotCurrent.IsWorldLot ? sim.LotCurrent.Name : "street";
                PlaceSim(sim, pos, fwd, "unseenskipwalk " + lot.Name);
                c[kUswSlot + UnseenSkipWalkCore.kCPlaced]++;
                try  // the Sim is moved: a throw in the log lines must not leave it there with EA's old failed plan (review 12-11 r7 F8)
                {
                    ShortcutLog(sim.FullName + " => " + lot.Name + " (unseenskipwalk from " + from + ")");
                    UswLog(sim.FullName + " npc, " + ii.GetType().Name + " -> " + lot.Name + ", plan " + failed.mType + ", placed at "
                        + pos.x.ToString("0.0") + "," + pos.z.ToString("0.0") + " from " + from);
                }
                catch (ResetException) { throw; }
                catch (Exception) { }
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                c[kUswSlot + UnseenSkipWalkCore.kCErrors]++;
                UswLog("error " + e.GetType().Name + ": " + e.Message);
                return false;
            }
        }

        // uswcascade, Route.Plan's side: true = a failed step of PlanRouteIntoLot in this task, left to EA's next step.
        static bool UswCascadeDefer(RoutePlanResult failed)
        {
            if (!sUswCascadeArmed || sUswCascade.Count == 0) return false;
            ulong task = Simulator.CurrentTask.Value;
            bool deferred;
            if (!sUswCascade.TryGetValue(task, out deferred)) return false;
            int step = UnseenSkipWalkCore.CascadeStep(ShortcutOn("uswcascade"), true, (int)failed.mType);
            int[] c = PatchCounters();
            if (step == UnseenSkipWalkCore.kStepNow) { c[UnseenSkipWalkCore.kCascadeSlot + UnseenSkipWalkCore.kCcNow]++; return false; }
            if (step != UnseenSkipWalkCore.kStepDefer) return false;
            if (!deferred) sUswCascade[task] = true;
            c[UnseenSkipWalkCore.kCascadeSlot + UnseenSkipWalkCore.kCcDeferred]++;
            return true;
        }

        // PlanRouteIntoLot's side (E500LotEntryHook): the NPC's own task enters the cascade. 0 = not ours (off, a household
        // or selected Sim, another task, nested, or a plan of our own replan), else the task to hand to UswCascadeTake.
        static ulong UswCascadeBegin(Sim actor)
        {
            if (!sUswCascadeArmed || actor == null || !ShortcutOn("uswcascade") || IsPlayerSim(actor)) return 0;  // household first: never a case
            if (Simulator.CurrentTask != actor.ObjectId) return 0;  // the pass takes only the Sim's own plans
            ulong task = Simulator.CurrentTask.Value;
            if (sUswCascade.ContainsKey(task) || (sUswTasks.Count > 0 && sUswTasks.ContainsKey(task))) return 0;
            if (sUswCascade.Count >= 64) return 0;  // bounded: full = the pass decides at each step as without the switch
            sUswCascade[task] = false;
            return task;
        }

        // The task leaves the cascade (also on a throw): true = a step was deferred.
        static bool UswCascadeTake(ulong task)
        {
            bool deferred;
            if (task == 0 || !sUswCascade.TryGetValue(task, out deferred)) return false;
            sUswCascade.Remove(task);
            return deferred;
        }

        // After PlanRouteIntoLot returned with a deferred step: EA's last step walked (the case the first-step decision got
        // wrong), or failed too and the pass decides now on that last plan. Placed = the same Route planned once more from
        // the lot (its own Route.Plan, under our nested mark, the backoff entry of the old start dropped). Not in a finally:
        // a reset unwinds past it.
        static void UswCascadeEnd(Route r)
        {
            int[] c = PatchCounters();
            const int s = UnseenSkipWalkCore.kCascadeSlot;
            RoutePlanResult fin = r.PlanResult;
            bool failed = fin.mType != RoutePlanResultType.Succeeded;
            if (!UnseenSkipWalkCore.CascadeEnd(true, failed)) { c[s + UnseenSkipWalkCore.kCcWalked]++; return; }
            c[s + UnseenSkipWalkCore.kCcEnd]++;
            if (!UswPlaceFor(r, fin)) return;
            c[s + UnseenSkipWalkCore.kCcPlaced]++;
            ulong task = Simulator.CurrentTask.Value;
            IScriptProxy proxy = r.Follower;
            if (proxy != null && sBackoff.Count > 0) sBackoff.Remove(new BackoffKey(proxy.ObjectId.Value, r.GetApproximateOriginalDestination()));
            if (sUswTasks.Count >= 64) sUswTasks.Clear();
            sUswTasks[task] = true;
            RoutePlanResult res;
            try { res = r.Plan(); }
            finally { sUswTasks.Remove(task); }
            bool ok = res.mType == RoutePlanResultType.Succeeded;
            c[kUswSlot + (ok ? UnseenSkipWalkCore.kCReplanOk : UnseenSkipWalkCore.kCReplanFail)]++;
            c[s + (ok ? UnseenSkipWalkCore.kCcReplanOk : UnseenSkipWalkCore.kCcReplanFail)]++;
        }

        public partial class RouteBackoffHook
        {
            // After a failed Route.Plan (kind 0): true = the Sim was placed on its trip's lot, the caller plans again.
            // Decides and moves only; the plan from the new spot is the caller's (one frame less under it, issue #92).
            bool UswPlace(RoutePlanResult failed)
            {
                if (!ShortcutOn("unseenskipwalk")) return false;  // read here too: the switch's live check (CheckLiveMap) is this hook
                if (UswCascadeDefer(failed)) return false;  // uswcascade: EA's next step of PlanRouteIntoLot first
                return UswPlaceFor(this, failed);
            }

            // The same route, planned once more from the lot, the way the unseen teleport plans from its goal (UfTeleport):
            // PlanBackoff with the unseen mark, below the memos that answer by the old start (the no-retry window, backoff's
            // entry for this Sim and goal, removed here: it was learned from the spot the Sim has left). The route-fail log and
            // the watchdog's memo get this plan's result too. No catch: a reset must unwind the Sim's stack.
            // okSlot / failSlot: the caller's counters (unseenskipmeet shares this plan, UnseenSkipMeet.cs); -1 = unseenskipwalk's.
            RoutePlanResult UswReplan(int okSlot = -1, int failSlot = -1)
            {
                ulong task = Simulator.CurrentTask.Value;
                IScriptProxy proxy = Follower;
                Vector3 dest = GetApproximateOriginalDestination();
                if (proxy != null && sBackoff.Count > 0) sBackoff.Remove(new BackoffKey(proxy.ObjectId.Value, dest));
                if (sUswTasks.Count >= 64) sUswTasks.Clear();  // bounded: a task killed inside its plan never removes itself
                sUswTasks[task] = true;
                uint t0 = SrcNowUs();
                RoutePlanResult r;
                bool marked = UfSend(1);
                try { r = PlanBackoff(marked); }
                finally { if (marked) UfSend(2); sUswTasks.Remove(task); }
                bool ok = r.mType == RoutePlanResultType.Succeeded;
                NotePlanResult(proxy, ok, this);
                RflPlan(this, 0, t0, r);
                if (okSlot < 0) { okSlot = kUswSlot + UnseenSkipWalkCore.kCReplanOk; failSlot = kUswSlot + UnseenSkipWalkCore.kCReplanFail; }
                PatchCounters()[ok ? okSlot : failSlot]++;
                return r;
            }
        }

        // Harness check (agent "check unseenskipwalk"): the rules as the game build sees them.
        public static object UnseenSkipWalkCheck(string what)
        {
            UnseenSkipWalkCore.Case k = new UnseenSkipWalkCore.Case();
            k.Failed = k.OwnTask = k.Travel = k.Npc = k.Standing = k.Plain = k.LotKind = k.GoalOnLot = k.LotUnseen = true;
            bool go = UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kGo;
            k.Npc = false;
            bool ctlHousehold = UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kNone;
            k.Npc = true; k.Why = UnseenFallbackCore.kNearViewers;
            bool ctlSeen = UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kSeen;
            k.Why = 0; k.LotUnseen = false;
            bool ctlDest = UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kDestSeen;
            k.LotUnseen = true; k.Followers = 1;
            bool ctlGroup = UnseenSkipWalkCore.Decide(k) == UnseenSkipWalkCore.kGroup;
            UnseenSkipWalkCore.SpotCase s = new UnseenSkipWalkCore.SpotCase();
            s.Found = s.StillCase = s.OnLot = s.Ground = s.Unseen = true;
            bool spot = UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotOk;
            s.SimThere = true;
            bool ctlSim = UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotBad;
            s.SimThere = false; s.Water = true;
            bool ctlPool = UnseenSkipWalkCore.Spot(s) == UnseenSkipWalkCore.kSpotBad;
            bool ok = go && ctlHousehold && ctlSeen && ctlDest && ctlGroup && spot && ctlSim && ctlPool;
            int[] c = PatchCounters();
            return (ok ? "OK" : "FAIL") + " unseenskipwalk: go " + go + ", household " + ctlHousehold + ", seen " + ctlSeen + ", dest seen " + ctlDest + ", group " + ctlGroup
                + ", spot " + spot + ", sim there " + ctlSim + ", pool " + ctlPool + "; armed " + sUswInstalled + ", switch " + ShortcutOn("unseenskipwalk")
                + ", cases " + c[kUswSlot] + ", placed " + c[kUswSlot + 1] + ", replan ok " + c[kUswSlot + 2] + " / failed " + c[kUswSlot + 3]
                + "; npcclipgrace " + ShortcutOn("npcclipgrace") + ", npc grace " + HhSharedCore.GraceFor(Instantiator.kClipGraceMinutes, Instantiator.kNpcClipGraceMinutes, ShortcutOn("npcclipgrace"), true).ToString("0.0")
                + " / household " + HhGraceMin().ToString("0.0") + " sim-min, npc answers " + c[kNcgNpc];
        }
    }
}
