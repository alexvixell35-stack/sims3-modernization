using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Controllers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // unseenskipmeet (docs/2002 §2, default off, NPCs only; rules in UnseenSkipMeetCore.cs). unseenskipwalk's sibling for
    // group outings (the 2026-12-11 approval: an NPC nobody can see may arrive at an off-screen destination after one failed
    // plan).
    //
    // [verified, decompiled GoHereWithHoldingInteraction.Run] a follower of a GoHereWithSituation (FollowerMeetUpAtPoint)
    // plans to a ring round the meeting point up to kNumberOfTimesToRoute (3) times, the point moved at random by
    // 1.5 x spacing after each failure; a failed walk still counts as a success when the Sim ends within kMaxFollowerRadius
    // (3.5 m) of the point. After the last failure the group's route callback gets false and the follower's exit reason is
    // RouteFailed. The logs of the last 60 soak runs (2026-12-11/12) hold 1,190 failed FollowerMeetUpAtPoint plans of unseen
    // NPCs (NoPath 664, NoDestination 526): the top unseen NPC failure no lot-trip fix covers (unseenskipwalk refuses
    // trips with followers, the trip shortcuts place leaders only).
    //
    // With the switch on, the first failed Route.Plan of such a follower ends the search: the Sim is placed on outdoor
    // ground within 3 m of the meeting point (EA's FindGoodLocation for its footprint, at most 3 m out) and the same Route is
    // planned once more from there (UswReplan, the unseen teleport's way). EA's Run goes on through its own code: a plan
    // that works is walked (a step or two), one that fails leaves the Sim inside EA's own success radius.
    //
    // Never: a household or selected Sim (IsPlayerSim first, true on any doubt), a group with one in it (leader or
    // follower), a Sim that is seen or not standing on foot, a pet, a horse, a Sim carrying a child, a boat leg, a swim
    // leg, a hover train meet-up, the non-radius branch (RouteToPoint: no success radius), the active household's lot, a
    // meeting point or spot in view, a room, a pool, a tomb or hidden room, a spot another Sim stands on. Any of them =
    // EA's failed plan stands, as today.
    //
    // The check runs at the end of RouteBackoffHook.PlanHook next to unseenskipwalk's (no swap of its own), armed only when
    // the tuning was on at load (ApplyUnseenSkipMeet, from ApplyTuned); the switch is read again per failed plan.
    // Counters 9600-9611 (UnseenSkipMeetCore.kC*). Check: UnseenSkipMeetCheck.
    public static partial class Fixes
    {
        static bool sUsmInstalled;
        static int sUsmLogged;
        static FieldInfo sUsmUseRadius, sUsmHoverTrain;
        // SimDescriptionId -> sim tick of the last placement (the loop guard)
        static readonly Dictionary<ulong, long> sUsmLast = new Dictionary<ulong, long>();
        // Sim object id -> what this fix did with that Sim's failed meet-up plans (last 8, read by the check's did: aid)
        static readonly Dictionary<ulong, List<string>> sUsmDid = new Dictionary<ulong, List<string>>();

        static void ApplyUnseenSkipMeet()
        {
            // called from ApplyTuned: the package tuning is set there. Default off: nothing is armed.
            if (sUsmInstalled || !Instantiator.kUnseenSkipMeet) return;
            const BindingFlags f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
            sUsmUseRadius = typeof(GoHereWithHoldingInteraction).GetField("mbUseRadius", f);
            sUsmHoverTrain = typeof(GoHereWithHoldingInteraction).GetField("mUseHoverTrain", f);
            World.OnWorldQuitEventHandler += delegate { sUsmLast.Clear(); sUsmDid.Clear(); };
            sUsmInstalled = true;
            AppliedLog().Add("unseenskipmeet: armed in Route.Plan's hook (radius field " + (sUsmUseRadius != null ? "ok" : "missing: never a case")
                + ", hover field " + (sUsmHoverTrain != null ? "ok" : "missing: never a case") + ")");
        }

        static void UsmLog(string s)
        {
            if (sUsmLogged >= 200) return;
            sUsmLogged++;
            DiagLine("unseenskipmeet: " + s);
        }

        // one outcome of a failed meet-up plan of this Sim (bounded: 256 Sims, 8 lines each)
        static void UsmDid(Sim sim, string what)
        {
            if (sim == null) return;
            ulong id = sim.ObjectId.Value;
            List<string> l;
            if (!sUsmDid.TryGetValue(id, out l))
            {
                if (sUsmDid.Count >= 256) sUsmDid.Clear();
                sUsmDid[id] = l = new List<string>();
            }
            if (l.Count >= 8) l.RemoveAt(0);
            l.Add(what);
        }

        // a live Sim by full name, null when none (the harness checks' did: / where: / age: arguments)
        static Sim UsmSim(string name)
        {
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (s != null && !s.HasBeenDestroyed && s.FullName == name) return s;
            return null;
        }

        // why a Sim is not an unseen standing Sim (the kept (seen) record and the check's seen: line): ufplan's why, the townie
        // camera rule, the posture (read only)
        static string UsmWhyText(Sim sim, int why)
        {
            string[] names = { "unseen", "not live", "gone", "household", "active or camera lot", "on screen", "near viewers", "held", "social seen" };
            return "why " + why + " " + (why >= 0 && why < names.Length ? names[why] : "?") + ", townie unseen " + TownieUnseen(sim, null)
                + ", posture " + (sim.Posture != null ? sim.Posture.GetType().Name : "none");
        }

        // RouteBackoff.cs: the plan from the placed spot (UswReplan) answered
        static void UsmNoteReplan(Route route, RoutePlanResult r)
        {
            IScriptProxy proxy = route.Follower;
            Sim sim = proxy != null ? proxy.Target as Sim : null;
            if (sim != null) UsmDid(sim, "replan " + r.mType + ": " + sim.FullName);
        }

        // the group of a meet-up in its radius branch, null when ii is not one (or a field could not be read)
        static GoHereWithSituation UsmGroup(InteractionInstance ii, out bool special)
        {
            special = false;
            FollowerMeetUpAtPoint m = ii as FollowerMeetUpAtPoint;
            if (m == null) return null;
            FollowerMeetUpAtPoint.Definition d = m.InteractionDefinition as FollowerMeetUpAtPoint.Definition;
            GoHereWithSituation g = d != null ? d.ParentSituation : null;
            if (g == null || !g.IsRunning) return null;
            object radius = sUsmUseRadius != null ? sUsmUseRadius.GetValue(m) : null;
            object hover = sUsmHoverTrain != null ? sUsmHoverTrain.GetValue(m) : null;
            Sim leader = g.Leader;
            special = !(radius is bool) || !(bool)radius || !(hover is bool) || (bool)hover || g.BoatWillBeUsed
                || (leader != null && leader.InteractionQueue != null && leader.InteractionQueue.GetHeadInteraction() is SwimHereWith);
            return g;
        }

        // the leader or a follower other than this Sim is a household or selected Sim (unknown scope counts)
        static bool UsmPlayerInGroup(GoHereWithSituation g, Sim self)
        {
            if (g.Leader == null || (!ReferenceEquals(g.Leader, self) && IsPlayerSim(g.Leader))) return true;
            List<Sim> fs = g.Followers;
            if (fs == null) return true;
            foreach (Sim s in new List<Sim>(fs)) if (s != null && !ReferenceEquals(s, self) && IsPlayerSim(s)) return true;
            return false;
        }

        public partial class RouteBackoffHook
        {
            // After a failed Route.Plan (kind 0): true = the follower was placed by its meeting point, the caller plans again.
            bool UsmPlace(RoutePlanResult failed)
            {
                // read here too: the switch's live check (CheckLiveMap) is this hook. Off (armed at load, set off after): compare mode,
                // the case and the spot are judged and a spot that would be taken is counted (9830), nothing moves
                return UsmPlaceFor(this, failed, ShortcutOn("unseenskipmeet"));
            }
        }

        static bool UsmPlaceFor(Route route, RoutePlanResult failed, bool on)
        {
            int[] c = PatchCounters();
            const int s0 = UnseenSkipMeetCore.kSlot;
            try
            {
                IScriptProxy proxy = route.Follower;
                Sim sim = proxy != null ? proxy.Target as Sim : null;
                if (sim == null || IsPlayerSim(sim)) return false;  // household rule first (PlayerSims.cs: true on any doubt)
                if (!GameStates.IsLiveState || GameStates.IsTravelling || GameStates.IsWorldShuttingDown) return false;
                UnseenSkipMeetCore.Case k = new UnseenSkipMeetCore.Case();
                k.Failed = failed.mType != RoutePlanResultType.Succeeded;
                k.Npc = true;
                k.OwnTask = Simulator.CurrentTask == sim.ObjectId;
                k.Nested = sUswTasks.Count > 0 && sUswTasks.ContainsKey(Simulator.CurrentTask.Value);
                if (!k.Failed || !k.OwnTask || k.Nested) return false;
                InteractionInstance ii = sim.CurrentInteraction;
                GoHereWithSituation g = UsmGroup(ii, out k.Special);
                k.Meet = g != null;
                if (!k.Meet) return false;
                SimDescription sd = sim.SimDescription;
                ulong id = sd.SimDescriptionId;
                long now = SimClock.CurrentTicks, last;
                k.Why = UfWhy(sim);
                k.Standing = k.Why == UnseenSkipMeetCore.kWhyUnseen && TownieUnseen(sim, null);
                k.Plain = sd.IsHuman && sd.ChildOrAbove && sim.CarryingChildPosture == null && sim.RabbitHoleCurrent == null;
                k.PlayerInGroup = UsmPlayerInGroup(g, sim);
                Vector3 goal = route.GetApproximateOriginalDestination();
                k.GoalValid = goal != Vector3.Origin && goal != Vector3.Invalid;
                Lot goalLot = k.GoalValid ? LotManager.GetLotAtPoint(goal) : null;
                k.GoalActiveLot = goalLot != null && goalLot == Household.ActiveHouseholdLot;
                k.GoalUnseen = k.GoalValid && FarFromViewers(goal) && UfGoalUnseen(goal);
                k.Loop = UnseenSkipMeetCore.Loop(sUsmLast.TryGetValue(id, out last), last, now, kUswLoopTicks);
                int d = UnseenSkipMeetCore.Decide(k);
                if (d == UnseenSkipMeetCore.kNone) return false;
                if (on) c[s0 + UnseenSkipMeetCore.kCCases]++;
                if (d != UnseenSkipMeetCore.kGo)
                {
                    if (on) c[s0 + UnseenSkipMeetCore.DecideCounter(d)]++;
                    UsmDid(sim, (on ? "" : "off: ") + "kept (" + UnseenSkipMeetCore.DecideName(d) + (d == UnseenSkipMeetCore.kSeen ? ": " + UsmWhyText(sim, k.Why) : "") + "): " + sim.FullName + ", plan " + failed.mType);
                    return false;
                }

                World.FindGoodLocationParams p = new World.FindGoodLocationParams(goal);
                p.MaximumSearchRadius = UnseenSkipMeetCore.kMeetMaxM;
                Vector3 pos, fwd;
                UnseenSkipMeetCore.SpotCase sc = new UnseenSkipMeetCore.SpotCase();
                sc.Found = GlobalFunctions.FindGoodLocation(sim, p, out pos, out fwd);
                if (sc.Found)
                {
                    // the search may yield: the Sim half of the case again, right before the move
                    sc.StillCase = !sim.HasBeenDestroyed && !IsPlayerSim(sim) && ReferenceEquals(sim.CurrentInteraction, ii) && g.IsRunning
                        && UfWhy(sim) == UnseenSkipMeetCore.kWhyUnseen && TownieUnseen(sim, null) && sim.CarryingChildPosture == null;
                    float dx = pos.x - goal.x, dz = pos.z - goal.z;
                    sc.DistM = (float)Math.Sqrt(dx * dx + dz * dz);
                    sc.Ground = UfOutdoorGround(pos);
                    sc.Water = BelowGroundOutdoors(pos);
                    sc.Hidden = TombRoomManager.IsPointInATombOrHiddenRoom(pos);
                    Lot spotLot = LotManager.GetLotAtPoint(pos);
                    sc.ActiveLot = spotLot != null && spotLot == Household.ActiveHouseholdLot;
                    sc.SimThere = UswSimAt(pos, sim);
                    sc.Unseen = FarFromViewers(pos) && UfGoalUnseen(pos);
                }
                int sp = UnseenSkipMeetCore.Spot(sc);
                if (sp != UnseenSkipMeetCore.kSpotOk)
                {
                    if (on) c[s0 + UnseenSkipMeetCore.SpotCounter(sp)]++;
                    UsmDid(sim, (on ? "" : "off: ") + "kept (spot " + UnseenSkipMeetCore.SpotName(sp) + "): " + sim.FullName + ", plan " + failed.mType);
                    return false;
                }
                string where = " at " + pos.x.ToString("0.0") + "," + pos.z.ToString("0.0") + ", " + sc.DistM.ToString("0.0") + " m from the meeting point "
                    + goal.x.ToString("0.0") + "," + goal.z.ToString("0.0");
                if (!on)
                {
                    c[UnseenSkipMeetCore.kWouldSlot]++;
                    UsmDid(sim, "off: would place: " + sim.FullName + ", plan " + failed.mType + where);
                    return false;
                }

                if (sUsmLast.Count >= kUswMaxSims) sUsmLast.Clear();
                sUsmLast[id] = now;
                PlaceSim(sim, pos, fwd, "unseenskipmeet");
                c[s0 + UnseenSkipMeetCore.kCPlaced]++;
                UsmDid(sim, "placed: " + sim.FullName + ", plan " + failed.mType + where);
                try  // the Sim is moved: a throw in the log lines must not leave it there with EA's old failed plan
                {
                    string leader = g.Leader != null ? g.Leader.FullName : "none";
                    UsmLog(sim.FullName + " npc, follower of " + leader + ", plan " + failed.mType + ", placed at " + pos.x.ToString("0.0") + ","
                        + pos.z.ToString("0.0") + ", " + sc.DistM.ToString("0.0") + " m from the meeting point");
                }
                catch (ResetException) { throw; }
                catch (Exception) { }
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e)
            {
                c[s0 + UnseenSkipMeetCore.kCErrors]++;
                UsmLog("error " + e.GetType().Name + ": " + e.Message);
                return false;
            }
        }

        // Harness check (agent "check unseenskipmeet"): the rules as the game build sees them. "did:<full name>": this fix's
        // outcomes for that Sim's failed meet-up plans; "seen:<full name>": the Sim half of the case now (why, townie camera
        // rule, posture). Read only (the forced repro unseenskipmeet-force).
        // "result": "unseenskipmeet result (switch on|off): would 9830=n, fixed 9601=n, errors 9611=n, ..." also to ts3native.log.
        // "force:<full name>": the forced repro's verdict line for that follower: BROKEN = off and a case this fix would have
        // placed (EA's failed plan stood), FIXED = on and placed, NOBUG = neither (declined or no failed plan).
        public static object UnseenSkipMeetCheck(string what)
        {
            if (what == "result")
            {
                int[] r = PatchCounters();
                const int b = UnseenSkipMeetCore.kSlot;
                string line = "unseenskipmeet result (switch " + (ShortcutOn("unseenskipmeet") ? "on" : "off") + "): would " + UnseenSkipMeetCore.kWouldSlot + "=" + r[UnseenSkipMeetCore.kWouldSlot]
                    + ", fixed " + (b + UnseenSkipMeetCore.kCPlaced) + "=" + r[b + UnseenSkipMeetCore.kCPlaced] + ", errors " + (b + UnseenSkipMeetCore.kCErrors) + "=" + r[b + UnseenSkipMeetCore.kCErrors]
                    + ", cases " + b + "=" + r[b] + ", replan ok " + (b + UnseenSkipMeetCore.kCReplanOk) + "=" + r[b + UnseenSkipMeetCore.kCReplanOk]
                    + ", replan failed " + (b + UnseenSkipMeetCore.kCReplanFail) + "=" + r[b + UnseenSkipMeetCore.kCReplanFail];
                DiagLine(line);
                return line;
            }
            if (what != null && what.StartsWith("force:", StringComparison.Ordinal))
            {
                Sim who = UsmSim(what.Substring(6));
                if (who == null) return "unseenskipmeet force: Sim not found";
                bool on = ShortcutOn("unseenskipmeet");
                List<string> l;
                string last = sUsmDid.TryGetValue(who.ObjectId.Value, out l) && l.Count > 0 ? l[l.Count - 1] : "nothing";
                bool would = false, placed = false;
                if (l != null) foreach (string ln in l) { if (ln.StartsWith("off: would place: ", StringComparison.Ordinal)) would = true; if (ln.StartsWith("placed: ", StringComparison.Ordinal)) placed = true; }
                string verdict = !on && would && !placed ? "BROKEN" : on && placed ? "FIXED" : "NOBUG";
                return "unseenskipmeet force (switch " + (on ? "on" : "off") + "): " + who.FullName + ", last " + last + ", now at " + who.Position.x.ToString("0.0") + ","
                    + who.Position.z.ToString("0.0") + ", " + (who.CurrentInteraction != null ? who.CurrentInteraction.GetType().Name : "no interaction") + "; verdict: " + verdict;
            }
            if (what != null && what.StartsWith("seen:", StringComparison.Ordinal))
            {
                Sim who = UsmSim(what.Substring(5));
                return who == null ? "seen: Sim not found" : "seen: " + who.FullName + ", " + UsmWhyText(who, UfWhy(who));
            }
            if (what != null && what.StartsWith("did:", StringComparison.Ordinal))
            {
                Sim who = UsmSim(what.Substring(4));
                List<string> l;
                return who == null ? "did: Sim not found" : "did: " + (sUsmDid.TryGetValue(who.ObjectId.Value, out l) && l.Count > 0 ? string.Join(" | did: ", l.ToArray()) : "nothing")
                    + "; now at " + who.Position.x.ToString("0.0") + "," + who.Position.z.ToString("0.0") + ", " + (who.CurrentInteraction != null ? who.CurrentInteraction.GetType().Name : "no interaction");
            }
            UnseenSkipMeetCore.Case k = new UnseenSkipMeetCore.Case();
            k.Failed = k.OwnTask = k.Meet = k.Npc = k.Standing = k.Plain = k.GoalValid = k.GoalUnseen = true;
            bool go = UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kGo;
            k.Npc = false;
            bool ctlHousehold = UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kNone;
            k.Npc = true; k.PlayerInGroup = true;
            bool ctlGroup = UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kGroup;
            k.PlayerInGroup = false; k.Special = true;
            bool ctlKind = UnseenSkipMeetCore.Decide(k) == UnseenSkipMeetCore.kKind;
            UnseenSkipMeetCore.SpotCase s = new UnseenSkipMeetCore.SpotCase();
            s.Found = s.StillCase = s.Ground = s.Unseen = true; s.DistM = 1f;
            bool spot = UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotOk;
            s.DistM = 3.4f;
            bool ctlFar = UnseenSkipMeetCore.Spot(s) == UnseenSkipMeetCore.kSpotBad;
            bool ok = go && ctlHousehold && ctlGroup && ctlKind && spot && ctlFar;
            int[] c = PatchCounters();
            const int s0 = UnseenSkipMeetCore.kSlot;
            return (ok ? "OK" : "FAIL") + " unseenskipmeet: go " + go + ", household " + ctlHousehold + ", player in group " + ctlGroup + ", kind " + ctlKind
                + ", spot " + spot + ", far spot " + ctlFar + "; armed " + sUsmInstalled + ", switch " + ShortcutOn("unseenskipmeet")
                + ", cases " + c[s0] + ", placed " + c[s0 + 1] + ", replan ok " + c[s0 + 2] + " / failed " + c[s0 + 3] + ", off: would place " + c[UnseenSkipMeetCore.kWouldSlot]
                + ", errors " + c[s0 + 11];
        }
    }
}
