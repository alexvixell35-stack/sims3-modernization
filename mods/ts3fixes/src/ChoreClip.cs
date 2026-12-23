using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // choreclip on the shared clip engine (ClipEngine.cs, CcPlan).
    //
    // choreclip / chorecliphh (docs/895 §9, default off; hh only with choreclip). A player's wish: more chores like the
    // boxed-in plant that a short clip after the grace would fix. [verified, decompiled] These chores walk to a ring or to
    // their own jig, not to the target's routing slot, so blockeduse's slot rules never take them, and reachuse only walks a
    // normal plan (no plan = kept): mopping (Terrain.Mopping.RouteToPuddle: a ring from 1 m in the puddle's room, then the
    // same without the footprint test), picking up or cleaning away a thing on the floor (CarrySystem.PickUp /
    // RouteToObjectRadius: trash and ash piles, newspapers, dishes, toys put away), raking (LeafPile.Rake.Run: the jig it
    // placed on the leaf tile, RouteToSlot of the jig) and fire pit chores (FirePit.RouteToFireplace: a ring at 1.1 m). All
    // end in SimRoutingComponent.DoRoute; a failed plan there runs the route-fail walk and the chore ends (the rake: its
    // tile is what rakeskip then remembers). EA's rings have no outer bound in the target's room, so these fail when no
    // place of the room can be reached (a door tile or a passage closed by an object, a replan on the way) or at the rake's
    // fixed jig.
    // Fix: a step of BlockedUse.cs's DoRoute chain after reachuse (RouteChore): the failed plan of a Sim whose running
    // interaction is of these kinds and whose route goes to that interaction's target (the first plan or a replan that
    // ended the walk with no exit reason) gets the engine above; a planned walk is walked, else the chain goes on (the
    // game's answer). Plants stay tendclip's, fires reachuse's, routing slots blockeduse's. With rakeskip on, a rake
    // clips first and remembers its tile only when the clip did not reach it. A case that was kept is not tried again for
    // kCcCoolMinutes (no grace on every replan of the same chore). The player's target is never changed.
    // Scope: choreclip = Sims the player does not control, chorecliphh = household and selected Sims (needs choreclip).
    // Humans only, never on the world lot. Off = compare mode: a failed plan of these kinds counts as "would". The step is
    // a no-op unless choreclip is on at load (Instantiator.kChoreClip). Counters 8660-8672: cases / grace walks / clip walks
    // / kept / would / exempt / walk stopped / errors / cooling / clip walks per kind (floor, small, rake, fire pit).
    // Check: ChoreClipCheck.
    public static partial class Fixes
    {
        const int kCcCases = 8660, kCcGrace = 8661, kCcClip = 8662, kCcKept = 8663, kCcWould = 8664, kCcExempt = 8665, kCcStopped = 8666, kCcErrors = 8667,
            kCcCooling = 8668, kCcFloor = 8669, kCcSmall = 8670, kCcRake = 8671, kCcFirePit = 8672;
        const float kCcNear = 2.5f;          // choreclip: objects this close to the place (flat) may be the ones that close it (a door tile 2 m off)
        const float kCcCoolMinutes = 30f;
        const int kCcMaxCool = 256;
        static readonly Dictionary<ulong, long> sCcCool = new Dictionary<ulong, long>();
        static FieldInfo sCcJigField;
        static bool sCcJigRead;
        static string sCcLast = "none";
        static int sChcLines;

        // ---- choreclip / chorecliphh ----

        sealed class CcCase
        {
            public int Kind; public Vector3 At; public Lot Lot; public GameObject Target, Jig; public RoutePlanResult Saved;
            public readonly List<ObjectGuid> Ignored = new List<ObjectGuid>(); public string Head; public List<GameObject> Doors; public bool LaneEnd;
        }

        static void CcLine(string s)
        {
            sCcLast = s;
            if (sChcLines++ < kTsLineMax) DiagLine("choreclip: " + s);
        }

        // the rake's jig (LeafPile.Rake.mJig, private): the object its route goes to
        static GameObject CcJig(InteractionInstance ia)
        {
            if (!sCcJigRead)
            {
                sCcJigRead = true;
                sCcJigField = typeof(LeafPile.Rake).GetField("mJig", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            }
            return sCcJigField != null ? sCcJigField.GetValue(ia) as GameObject : null;
        }

        // Does the route hold a slot destination of object o?
        static bool CcSlotOf(Route r, GameObject o)
        {
            BuRec rec;
            if (o == null || !sBuRecs.TryGetValue(r.Handle, out rec)) return false;
            for (int i = 0; i < rec.N; i++)
                if (rec.D[i] != null && ReferenceEquals(rec.D[i].mTargetObject, o)) return true;
            return false;
        }

        static ulong CcCoolKey(Sim sim, Vector3 at)
        {
            return sim.ObjectId.Value ^ ((ulong)(long)(at.x * 2f) * 73856093UL) ^ ((ulong)(long)(at.z * 2f) * 19349663UL) ^ ((ulong)(long)at.y * 83492791UL) ^ 0x5bd1e995UL;
        }

        static int CcKindCounter(int kind)
        {
            return kind == ChoreClipCore.kFloor ? kCcFloor : kind == ChoreClipCore.kSmall ? kCcSmall : kind == ChoreClipCore.kRake ? kCcRake : kCcFirePit;
        }

        // A failed plan of a choreclip kind. Null = not choreclip's (or off, exempt, cooling): the chain goes on. Reads and counts.
        static CcCase CcBegin(Sim sim, Route r, bool afterWalk)
        {
            if (!Instantiator.kChoreClip || sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || r.ExecutionFromNonSimTaskIsSafe) return null;
            RoutePlanResult pr = r.PlanResult;
            InteractionInstance ia = sim.CurrentInteraction;
            if (ia == null || !(ReachUseCore.PlanKind((int)pr.mType) || (int)pr.mType == TendClipCore.kPortalLocked) || !BuSimOk(sim)) return null;
            IGameObject t = ia.Target;
            GameObject jig = ia is LeafPile.Rake ? CcJig(ia) : null;
            int ru = RuKindOf(ia);
            int kind = ChoreClipCore.Kind(BuIsSlotRoute(r), jig != null && CcSlotOf(r, jig), ru == ReachUseCore.kFire, ru == ReachUseCore.kFloor,
                ru == ReachUseCore.kSmall, ru == ReachUseCore.kPlant, ia is ToyBoxToy.PutAway, t is FirePit);
            if (kind == ChoreClipCore.kNone) return null;
            bool terrain = t is Terrain;
            Vector3 goal = r.GetApproximateOriginalDestination();
            Vector3 at;
            if (kind == ChoreClipCore.kRake)
            {
                if (!BuValid(goal) || BuFlat(goal, jig.Position) > kRuGoalSlack) goal = jig.Position;
                at = goal;
            }
            else
            {
                if (!BuValid(goal) && !terrain && t != null) goal = t.Position;
                bool known = BuValid(goal);
                if (!ReachUseCore.GoalAtTarget(terrain, known, known && !terrain && t != null ? BuFlat(goal, t.Position) : 0f, kRuGoalSlack)) return null;
                at = terrain || t == null ? goal : t.Position;
            }
            Lot lot = LotManager.GetLotAtPoint(at);
            if (lot == null || lot.IsWorldLot || sim.LotCurrent != lot) return null;
            List<GameObject> doors;
            string lockWhy;
            LotLocation loc = LotLocation.Invalid;
            World.GetLotLocation(at, ref loc);
            int k18 = CcPortalLock(sim, pr, lot, loc.mRoom, out doors, out lockWhy);
            if (!ChoreClipCore.PlanKind((int)pr.mType, k18))
            {
                CcLine(BuWho(sim) + " " + sim.FullName + ", " + ia.GetType().Name + ": PortalLocked kept as EA's (" + lockWhy + ")");
                return null;
            }
            int[] c = PatchCounters();
            int d = ChoreClipCore.Scope(true, sim.IsHuman, IsPlayerSim(sim), ShortcutOn("choreclip"), ShortcutOn("chorecliphh"));
            if (d == HhSharedCore.kWould) { c[kCcWould]++; return null; }
            if (d != HhSharedCore.kGo) { c[kCcExempt]++; return null; }
            long last;
            if (sCcCool.TryGetValue(CcCoolKey(sim, at), out last) && BlockedUseCore.Cooling(SimClock.CurrentTicks, last, SimClock.ConvertToTicks(kCcCoolMinutes, TimeUnit.Minutes)))
            { c[kCcCooling]++; return null; }
            c[kCcCases]++;
            CcCase q = new CcCase();
            q.Kind = kind; q.At = at; q.Lot = lot; q.Target = t as GameObject; q.Jig = jig; q.Saved = pr; q.Doors = doors; q.LaneEnd = k18 == TendClipCore.kLaneEnd;
            q.Head = BuWho(sim) + " " + sim.FullName + ", " + ia.GetType().Name + " -> " + (t != null ? t.GetType().Name : "?") + " at " + BuAt(at)
                + " (" + ChoreClipCore.Name(kind) + ", " + pr.mType + (k18 == TendClipCore.kLaneEnd ? " lane end: " + lockWhy : "") + ", blocker 0x" + pr.mBlockerObjectId.ToString("X") + (afterWalk ? ", after a walk" : "") + ")";
            return q;
        }

        // The engine for a choreclip case. kGrace / kClip: r holds the plan to walk; kKeep: r as it was, the case cools down.
        static int CcStep(Sim sim, Route r, CcCase q)
        {
            GameObject target = q.Target, jig = q.Jig;
            Vector3 end;
            string why;
            int step = CcPlan(sim, r, q.Saved, q.At, q.Lot, delegate(GameObject o) { return o == target || o == jig || o is Terrain; },
                kCcNear, ChoreClipCore.EndMax(q.Kind), q.Ignored, q.Doors, q.LaneEnd, out end, out why);
            int[] c = PatchCounters();
            if (step == TendClipCore.kGrace) { c[kCcGrace]++; CcLine(q.Head + ": open after the grace, walks"); }
            else if (step == TendClipCore.kClip)
            {
                c[kCcClip]++;
                c[CcKindCounter(q.Kind)]++;
                CcLine(q.Head + ": walks through " + q.Ignored.Count + " object(s) to " + BuAt(end) + " (" + why + ")");
            }
            else
            {
                c[kCcKept]++;
                if (sCcCool.Count >= kCcMaxCool) sCcCool.Clear();
                sCcCool[CcCoolKey(sim, q.At)] = SimClock.CurrentTicks;
                CcLine(q.Head + ": kept, " + why);
            }
            return step;
        }

        static void CcError(Route r, CcCase q)
        {
            PatchCounters()[kCcErrors]++;
            try
            {
                if (q == null) return;
                CcUnignore(r, q.Ignored);
                r.PlanResult = q.Saved;
            }
            catch (ResetException) { throw; }
            catch (Exception) { }  // the error is counted above; this only restores the plan
        }

        // repros choreclip-trash-check / choreclip-puddle-check: "run" the rules with controls (no game state), "result" the counters
        // and the last line; result also logs "choreclip result (switch on|off): would 8664=n, fixed 8662=n, errors 8667=n, ..."
        public static string ChoreClipCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                // one log line for the queue (logRequire reads ts3native.log): fixed = clip walks; grace walks and the rest follow
                string line = "choreclip result (switch " + (ShortcutOn("choreclip") ? "on" : "off") + "): would " + kCcWould + "=" + c[kCcWould]
                    + ", fixed " + kCcClip + "=" + c[kCcClip] + ", errors " + kCcErrors + "=" + c[kCcErrors] + ", grace " + kCcGrace + "=" + c[kCcGrace]
                    + ", kept " + kCcKept + "=" + c[kCcKept] + ", cases " + kCcCases + "=" + c[kCcCases] + ", exempt " + kCcExempt + "=" + c[kCcExempt]
                    + ", stopped " + kCcStopped + "=" + c[kCcStopped] + ", cooling " + kCcCooling + "=" + c[kCcCooling] + ", floor " + kCcFloor + "=" + c[kCcFloor]
                    + ", small " + kCcSmall + "=" + c[kCcSmall] + ", rake " + kCcRake + "=" + c[kCcRake] + ", firepit " + kCcFirePit + "=" + c[kCcFirePit]
                    + "; installed=" + Instantiator.kChoreClip + " hh=" + (ShortcutOn("chorecliphh") ? "on" : "off");
                DiagLine(line);
                return line + "; last: " + sCcLast;
            }
            bool controls = ChoreClipCore.Kind(false, false, false, true, false, false, false, false) == ChoreClipCore.kFloor
                && ChoreClipCore.Kind(false, false, false, false, false, false, true, false) == ChoreClipCore.kSmall
                && ChoreClipCore.Kind(true, true, false, false, false, false, false, false) == ChoreClipCore.kRake
                && ChoreClipCore.Kind(true, false, false, false, true, false, false, false) == ChoreClipCore.kNone
                && ChoreClipCore.Kind(false, false, false, false, false, true, false, false) == ChoreClipCore.kNone
                && ChoreClipCore.Kind(false, false, true, false, false, false, false, true) == ChoreClipCore.kNone
                && ChoreClipCore.Scope(true, true, true, false, true) == HhSharedCore.kWould && ChoreClipCore.Scope(true, true, true, true, false) == HhSharedCore.kExempt
                && ChoreClipCore.EndOk(1f, 0f, false, false, 1.6f) && !ChoreClipCore.EndOk(1f, 0f, false, false, 0.5f) && !ChoreClipCore.EndOk(1f, 0f, true, false, 1.6f)
                && ChoreClipCore.PlanKind(18, TendClipCore.PortalLock(18, false, 0)) && !ChoreClipCore.PlanKind(18, TendClipCore.PortalLock(18, true, 0))
                && !ChoreClipCore.PlanKind(18, TendClipCore.PortalLock(18, false, 1))
                && TendClipCore.GoalStepFailure(18) && TendClipCore.GoalStepFailure(10) && !TendClipCore.GoalStepFailure(16);
            int d = ChoreClipCore.Scope(true, true, true, ShortcutOn("choreclip"), ShortcutOn("chorecliphh"));
            return "choreclip check: controls ok=" + controls + ", installed=" + Instantiator.kChoreClip + ", household decision " + d
                + ", verdict: " + (controls && Instantiator.kChoreClip && d == HhSharedCore.kGo ? "FIXED" : "BROKEN");
        }
    }
}
