using System;
using System.Runtime.CompilerServices;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // tendskip / tendskiphh (docs/891, default off). Tend Garden kept walking at a plant it cannot reach.
    //
    // [verified, decompiled] Plant.TendGarden<T>.Run wraps the plant's chores (harvest, weed, water, optimum
    // fertilize, emotion charge) one after another on its target. Each wrapped chore starts with
    // Plant.DoPlantRouteAndCheckInUse (a radial plan to the plant's soil, DoRoute, RouteFailed on a failed route).
    // After a failed chore the next one is still tried: IsChainingPermitted lets RouteFailed through and
    // TryWrappedInteraction clears the exit reasons first, so a boxed-in plant that needs three chores is planned three
    // times from the same spot, each with the route-fail balloon. Only after the last chore does the run add the plant
    // to IgnorePlants and continue with the nearest other plant. EA's own chains of one chore (WaterPlant, WeedPlant)
    // drop a plant after one failed route: that is the intent the wrapped loop misses.
    // [verified, player log 1209c] George's TendGarden planned to one frostable plant boxed in by a fairy floor lamp 5
    // times in two runs (3 in one run, the Sim standing still between tries).
    //
    // Fix: Plant.DoPlantRouteAndCheckInUse swapped. A final failed route (our DoRoute rules included) of a Sim whose
    // current interaction is a Tend Garden is remembered with that run and the object; a later route of the same run
    // to the same object answers at once as EA's failed route does (RouteFailed, false), with no plan and no balloon.
    // The run then ends its chores on that plant and goes on to the next plant as EA's loop does. The player's pick is
    // still tried first and keeps EA's full answer; no other target is chosen than EA's loop would choose.
    // Scope: tendskip = Sims the player does not control; tendskiphh = household and selected Sims, only with tendskip
    // on (Tend Garden is user-directed only, so in practice this is the household switch). Off = compare mode:
    // counted as "would". Installed only when tendskip is on at load (ApplyTuned).
    // Counters 8420-8424: skipped / would / exempt / remembered / errors. Check: TendSkipCheck.
    public static partial class Fixes
    {
        const int kTsSkipped = 8420, kTsWould = 8421, kTsExempt = 8422, kTsRemembered = 8423, kTsErrors = 8424;
        static readonly TendSkipCore sTs = new TendSkipCore();
        static bool sTsPatched;
        static string sTsLast = "none";
        static int sTsLines;
        const int kTsLineMax = 100;

        static void ApplyTendSkip()
        {
            if (!Instantiator.kTendSkip) return;
            sTsPatched = Patch(typeof(Plant), "DoPlantRouteAndCheckInUse", new Type[] { typeof(Sim), typeof(IGameObject) }, typeof(TsRouteHook), "RouteHook", "RouteOrig");
        }

        // the run: the Tend Garden the Sim is running, 0 = none (other gardening chains keep EA's code)
        static int TsRun(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed) return 0;
            InteractionInstance ia = sim.CurrentInteraction;
            return ia is Plant.ITendGarden ? RuntimeHelpers.GetHashCode(ia) : 0;
        }

        static void TsLine(string s)
        {
            sTsLast = s;
            if (sTsLines++ < kTsLineMax) DiagLine("tendskip: " + s);
        }

        // true = answer as a failed route without planning
        static bool TsBefore(Sim sim, int run, IGameObject obj)
        {
            if (sTs.Count == 0 || !sTs.Skip(sim.ObjectId.Value, run, obj.ObjectId.Value)) return false;
            int[] c = PatchCounters();
            int d = TendSkipCore.Decide(ShortcutOn("tendskip"), ShortcutOn("tendskiphh"), IsPlayerSim(sim));
            string what = sim.FullName + " " + sim.CurrentInteraction.GetType().Name + " -> " + obj.GetType().Name + " 0x" + obj.ObjectId.Value.ToString("X");
            if (d == TendSkipCore.kWould) { c[kTsWould]++; TsLine("would skip (off): " + what + ", its route failed earlier in this run"); return false; }
            if (d == TendSkipCore.kExempt) { c[kTsExempt]++; return false; }
            c[kTsSkipped]++;
            TsLine(BuWho(sim) + " " + what + ": its route failed earlier in this run, not planned again");
            return true;
        }

        static void TsAfter(Sim sim, int run, IGameObject obj, bool ok)
        {
            ulong id = sim.ObjectId.Value, oid = obj.ObjectId.Value;
            if (ok) { if (sTs.Count != 0) sTs.Reached(id, run, oid); return; }
            if (!sim.HasExitReason(ExitReason.RouteFailed)) return;  // object in use, cancelled: not a reach problem
            if (sTs.Failed(id, run, oid)) PatchCounters()[kTsRemembered]++;
        }

        public static class TsRouteHook
        {
            public static bool RouteHook(Sim sim, IGameObject plantObj)
            {
                int run = 0;
                try
                {
                    if (plantObj != null) run = TsRun(sim);
                    if (run != 0 && TsBefore(sim, run, plantObj))
                    {
                        sim.AddExitReason(ExitReason.RouteFailed);  // EA's answer for a failed plant route
                        return false;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTsErrors]++; run = 0; }
                bool ok = RouteOrig(sim, plantObj);
                if (run != 0)
                {
                    try { TsAfter(sim, run, plantObj, ok); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kTsErrors]++; }
                }
                return ok;
            }
            public static bool RouteOrig(Sim sim, IGameObject plantObj) { return false; }  // receives Plant.DoPlantRouteAndCheckInUse's body
        }

        // repro tendskip-check: "run" the rule with controls (no game state), "result" counters and the last line
        public static string TendSkipCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
                return "tendskip: patched=" + sTsPatched + " on=" + ShortcutOn("tendskip") + " hh=" + ShortcutOn("tendskiphh") + " skipped=" + c[kTsSkipped]
                    + " would=" + c[kTsWould] + " exempt=" + c[kTsExempt] + " remembered=" + c[kTsRemembered] + " errors=" + c[kTsErrors] + " last: " + sTsLast;
            TendSkipCore m = new TendSkipCore();
            bool controls = TendSkipCore.Decide(false, true, true) == TendSkipCore.kWould && TendSkipCore.Decide(true, false, true) == TendSkipCore.kExempt
                && TendSkipCore.Decide(true, false, false) == TendSkipCore.kGo && TendSkipCore.Decide(true, true, true) == TendSkipCore.kGo
                && !m.Skip(1, 7, 9) && m.Failed(1, 7, 9) && !m.Skip(1, 7, 10) && !m.Skip(1, 8, 9) && m.Count == 0;
            m.Failed(1, 7, 9);
            bool repeat = m.Skip(1, 7, 9);
            int d = TendSkipCore.Decide(ShortcutOn("tendskip"), ShortcutOn("tendskiphh"), true);
            bool fixedNow = repeat && d == TendSkipCore.kGo;
            return "tendskip check: controls ok=" + controls + ", members found=" + sTsPatched + ", household decision " + d + ", verdict: " + (fixedNow ? "FIXED" : "BROKEN");
        }
    }
}
