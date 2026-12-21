using System;
using Sims3.Gameplay.Actors;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // deadgoal / deadgoalhh (default off, 2026-12-20). A plan to a lot that cannot be reached fails only after a full search of
    // the world graph, on the sim thread for every sync plan. Icopolis ico-1220n: a homeless townie's GoToVirtualHomeInternal
    // (Lot.PlanToLotEx to a random lot, "Almost Unreachable Place", no doors) failed after 1,916 ms, the worst freeze of the
    // run; four other Sims' plans waited ~3 s behind it; boattrip's extra plans followed. EA's answer to that failure is the
    // same for every Sim (the townie fades out where it stands), so the search buys nothing the next time.
    // iafailmemo remembers a failure per Sim + interaction; this remembers it per goal lot for every Sim: a plan that failed
    // with an empty path (FailedBecauseNoPathToDestination) after at least DeadGoalCore.kMinMs (100 ms), from outside the goal
    // lot, with no Sim or vehicle named as blocker (those move away), is kept for kWindowMs (120 s real) by goal (the goal lot
    // and a 4 m cell of the goal point: another object on that lot is another goal), route options (IaOpts) and the
    // follower's age/species flags. A later plan to that goal with the same options and flags gets the remembered failure
    // without planning (FailFast, as iafailmemo) when its start (the start lot, or a 32 m street cell) failed too, or when
    // kAnyStarts (3) different starts failed: then the goal is out of reach from anywhere. Plans inside the goal lot are
    // never remembered or answered (a bathroom taken for a moment).
    // Lot goals (2026-12-20, ico-1220r): an interaction whose target is a Lot (GoHome, visits) plans to a lot route whose
    // goal point changes on every try (lot entry points, PlanToLotCore), so the 4 m cell never repeated: an NPC living on
    // Icopolis "Main Street, 102" (hidden rooms 9 and 12: EA's CommonDoor.IsAllowedThrough locks every door into a hidden
    // room for every Sim) failed GoHome 50+ times, each a 250-531 ms worker search (2,270 nodes, 132 of 136 door asks
    // locked) holding the route lock, and a household toddler's sync plan waited 1,606 ms behind two of them. Such goals are
    // keyed by the goal lot alone. Called from IaAnswer / IaNote (RouteBackoff.cs), so every plan kind and every
    // plan hook that has iafailmemo has this. deadgoal = Sims the player does not control, deadgoalhh = household and
    // selected Sims (HhSharedCore.Scope). Nothing is saved. Counters [4064] answered, [4065] remembered, [4066] ms of the
    // remembered plans the answers stood for. Rules: DeadGoalCore.cs (tools/selftest/deadgoal).
    public static partial class Fixes
    {
        const int kDgAnswered = 4064, kDgRemembered = 4065, kDgMsSaved = 4066;
        static readonly DeadGoalCore sDg = new DeadGoalCore();
        static int sDgLines;

        public partial class RouteBackoffHook
        {
            // a lot id, or a 32 m street cell with the top bit set (street starts far apart are different starts)
            // the goal key: the goal lot and a 4 m cell of the goal point; 0 = not a cross-lot goal
            // A plan a deadline cut (KindDeadlines, PlanDeadlineMs, the unseen fallback) fails as the game's own no-path: ts3native
            // CUT ANY? (UfSend 5, answers once) says so. Sticky for this route for 1 s, so deadgoal and boattripdead (BoatTrip.cs) both
            // skip it when either asked first. The game and older ts3native answer false: the memo then learns as before.
            static object sCutRoute;
            static int sCutTick;
            bool PlanWasCut()
            {
                if (UfSend(5)) { sCutRoute = this; sCutTick = System.Environment.TickCount; return true; }
                return ReferenceEquals(sCutRoute, this) && NoStartCore.Within(System.Environment.TickCount, sCutTick, 1000);
            }

            // BtAfter plans again on the same route after the hooked plan failed. The hooked plan's cut must not speak for those
            // plans (2026-12-21 ico-1220s: a cut GoToVirtualHome plan, then BtStart's uncut 1,006 ms no-path on foot; the 1 s
            // sticky skipped BtMarkDeadGoal, so each Sim sent to that lot froze the game ~1.2 s). Reset takes the native answer for
            // the hooked plan and clears the sticky; Restore puts it back for IaNote, which sees the hooked plan's result.
            bool PlanCutReset() { bool cut = PlanWasCut(); if (ReferenceEquals(sCutRoute, this)) sCutRoute = null; return cut; }
            void PlanCutRestore(bool cut) { if (cut) { sCutRoute = this; sCutTick = System.Environment.TickCount; } }

            static ulong DgGoal(Sim sim, Vector3 goal, ulong startKey)
            {
                ulong gl = IaLot(goal);
                if (gl == 0 || gl == startKey) return 0;
                Sims3.Gameplay.Interactions.InteractionInstance ia = sim.CurrentInteraction;
                if (ia != null && ia.Target is Sims3.Gameplay.Core.Lot && ((Sims3.Gameplay.Core.Lot)ia.Target).LotId == gl)
                    return unchecked(gl * 1000003UL) ^ 0xFFFFFFFFUL;  // the whole lot: the cell key of x and z in [-4, 0), off every world
                return DgCell(gl, goal);
            }

            static ulong DgCell(ulong gl, Vector3 goal)
            {
                uint cx = unchecked((uint)(int)Math.Floor(goal.x / 4f)) & 0xFFFF, cz = unchecked((uint)(int)Math.Floor(goal.z / 4f)) & 0xFFFF;
                ulong k = unchecked(gl * 1000003UL) ^ (((ulong)cx << 16) | cz);
                return k != 0 ? k : 1;
            }

            static ulong DgStart(Vector3 p)
            {
                ulong l = IaLot(p);
                if (l != 0 || p == Vector3.Invalid) return l;
                uint cx = unchecked((uint)(int)Math.Floor(p.x / 32f)) & 0xFFFFFF, cz = unchecked((uint)(int)Math.Floor(p.z / 32f)) & 0xFFFFFF;
                return 0x8000000000000000UL | ((ulong)cx << 24) | cz;
            }

            bool DgScope(Sim sim, out bool player)
            {
                player = IsPlayerSim(sim);
                return HhSharedCore.Scope(true, sim.IsHuman, player, ShortcutOn("deadgoal"), ShortcutOn("deadgoalhh")) == HhSharedCore.kGo;
            }

            bool DgAnswer(int kind, Vector3 from, out RoutePlanResult res)
            {
                res = default(RoutePlanResult);
                if (sDg.Count == 0) return false;
                try
                {
                    Vector3 start, goal;
                    Sim sim = IaSim(kind, from, out start, out goal);
                    bool player;
                    if (sim == null || !DgScope(sim, out player)) return false;
                    ulong st = DgStart(start), gl = DgGoal(sim, goal, st);
                    if (gl == 0) return false;
                    object o;
                    int ms;
                    bool any;
                    if (!sDg.Answer(gl, st, IaOpts(this), FollowerAgeGenderSpecies, System.Environment.TickCount, out o, out ms, out any)) return false;
                    int[] c = PatchCounters();
                    c[kDgAnswered]++;
                    c[kDgMsSaved] += ms;
                    res = FailFast((RoutePlanResult)o);
                    if (sDgLines < 20 && DiagLine("deadgoal: " + sim.FullName + (player ? " (household) " : " (npc) ") + IaName(sim) + " to lot 0x" + IaLot(goal).ToString("X") + " at " + V(goal)
                        + ": failed " + (any ? "from " + DeadGoalCore.kAnyStarts + " starts" : "from this start") + " within " + DeadGoalCore.kWindowMs / 1000
                        + " s, remembered plan " + ms + " ms, answered without planning")) sDgLines++;
                    return true;
                }
                catch (ResetException) { throw; }
                catch (Exception) { return false; }  // on any doubt the Sim plans as usual
            }

            void DgNote(int kind, Vector3 from, RoutePlanResult r, uint t0)
            {
                if (r.mType != RoutePlanResultType.FailedBecauseNoPathToDestination || r.mBlockerType == RouteBlockerType.Sim || r.mBlockerType == RouteBlockerType.Vehicle) return;
                if (!ShortcutOn("deadgoal") && !ShortcutOn("deadgoalhh")) return;
                if (PlanWasCut()) { PatchCounters()[4069]++; return; }  // cut, not proven: the next plan may get there
                try
                {
                    int ms = unchecked((int)((SrcNowUs() - t0) / 1000));
                    Vector3 start, goal;
                    Sim sim = IaSim(kind, from, out start, out goal);
                    bool player;
                    if (sim == null || !DgScope(sim, out player)) return;
                    ulong st = DgStart(start), gl = DgGoal(sim, goal, st);
                    if (!DeadGoalCore.Worth(true, gl, ms)) return;
                    ulong cell = DgCell(IaLot(goal), goal);  // a whole-lot key answers only after two cells of the lot failed (DeadGoalCore)
                    sDg.Remember(gl, st, IaOpts(this), FollowerAgeGenderSpecies, System.Environment.TickCount, ms, r, cell != gl ? cell : 0);
                    PatchCounters()[kDgRemembered]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { }
            }
        }
    }
}
