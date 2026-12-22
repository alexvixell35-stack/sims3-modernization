using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rainstartcheap (tuning kRainStartCheap, ON by default; docs/2955). Exact reorder, same Sims cancelled.
    //
    // [verified, decompiled SeasonsManager.WeatherManager.ConsiderCancellingSimInteractions] When rain or another
    // precipitation event starts, EA walks every Sim on every lot and asks, in this order: in world, no role, not on a
    // service job, not a ghost, not dying, NOT SHELTERED (lot lookup plus the native roof test), and only then the cheap
    // part: a current interaction, at Autonomous priority or lower, with a tradeoff that is social or flagged FunExit /
    // StressExit. Such a Sim gets ExitReason.CanceledByScript. Most Sims fail the cheap part (no interaction, a player
    // order, no fun / stress exit), so the shelter test ran for nothing.
    // Fix: the cheap part first, the shelter test only for a Sim it would cancel. Every test is a read (queue head,
    // priority, tradeoff flags; position, lot, roof), so the order cannot change the answer. A Sim with no interaction
    // queue, or whose cheap part throws, takes EA's order, so EA's own exceptions stay where they were.
    // All Sims, household included (identical result). Rare path (once per precipitation start, docs/596 section 5), so the
    // gain is small; no census shows it hot. The hook goes in only when the switch is on at load.
    //
    // Counters: [31050] shelter tests skipped, [31051] shelter tests run, [31052] would (runtime switch off: shelter tests
    // EA ran for Sims the cheap part rejects), [31053] errors, [31054] passes, [31055] Sims cancelled by our pass.
    // Check: RainStartCheapChecks.cs.
    public static partial class Fixes
    {
        const int kRstSkipped = 31050, kRstRun = 31051, kRstWould = 31052, kRstErrors = 31053, kRstPasses = 31054, kRstCancels = 31055;
        static readonly Type sRstWm = B13Nested(typeof(SeasonsManager), "WeatherManager");
        static readonly MethodInfo sRstTarget = sRstWm == null ? null : sRstWm.GetMethod("ConsiderCancellingSimInteractions", BindingFlags.Static | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        static bool sRstPatched;

        static void ApplyRainStartCheap()
        {
            if (!ShortcutOn("rainstartcheap")) return;
            if (sRstTarget == null) { AppliedLog().Add("rainstartcheap: not found: SeasonsManager+WeatherManager.ConsiderCancellingSimInteractions"); return; }
            sRstPatched = Patch(typeof(SeasonsManager).GetNestedType("WeatherManager", BindingFlags.NonPublic), "ConsiderCancellingSimInteractions", Type.EmptyTypes, typeof(RstHook), "ConsiderHook", "ConsiderOrig");
        }

        // Pure: is the Sim cancelled? EA tests the shelter first, ours the interaction first; same truth table.
        internal static bool RstActs(bool wants, bool sheltered) { return wants && !sheltered; }
        internal static bool RstActsEa(bool wants, bool sheltered) { return !sheltered && wants; }

        // EA's tests before the shelter test.
        static bool RstEligible(Sim s)
        {
            return !(!s.InWorld || s.SimDescription.AssignedRole != null || ServiceSituation.IsSimOnJob(s) || s.IsGhostOrHasGhostBuff || s.IsDying());
        }

        // EA's tests after the shelter test: is the current interaction one the rain cancels? Reads only.
        static bool RstWants(Sim s)
        {
            InteractionInstance ci = s.InteractionQueue.GetCurrentInteraction();
            if (ci == null || ci.GetPriority().Level > InteractionPriorityLevel.Autonomous) return false;
            InteractionObjectPair p = ci.InteractionObjectPair;
            if (p == null) return false;
            Tradeoff t = p.Tradeoff;
            return t != null && (ci.IsSocialInteraction || t.FunExit || t.StressExit);
        }

        // The cheap part, when it can be asked first without moving an EA exception. false: take EA's order for this Sim.
        static bool RstCheapFirst(Sim s, out bool wants)
        {
            wants = false;
            if (s.InteractionQueue == null) return false;
            try { wants = RstWants(s); return true; }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRstErrors]++; return false; }
        }

        // EA's pass with the cheap part first. Throws where EA's pass throws.
        static void RstPass()
        {
            int[] c = PatchCounters();
            c[kRstPasses]++;
            foreach (Lot lot in LotManager.AllLots)
            {
                List<Sim> list = lot.GetSims() as List<Sim>;   // EA's cast (Lot.mSims is a List<Sim>)
                foreach (Sim s in list)
                {
                    if (!RstEligible(s)) continue;
                    bool wants, known = RstCheapFirst(s, out wants);
                    if (known && !wants) { c[kRstSkipped]++; continue; }
                    c[kRstRun]++;
                    if (SeasonsManager.IsShelteredFromPrecipitation(s)) continue;
                    if (!known) wants = RstWants(s);   // EA's order: its exception, if any, leaves from here as before
                    if (wants) { s.AddExitReason(ExitReason.CanceledByScript); c[kRstCancels]++; }
                }
            }
        }

        // Runtime switch off: counts the shelter tests EA's pass is about to run for nothing. Reads only.
        static void RstCountWould()
        {
            int[] c = PatchCounters();
            try
            {
                foreach (Lot lot in LotManager.AllLots)
                {
                    List<Sim> list = lot.GetSims() as List<Sim>;
                    if (list == null) continue;
                    foreach (Sim s in list)
                    {
                        bool wants;
                        if (s != null && s.SimDescription != null && RstEligible(s) && RstCheapFirst(s, out wants) && !wants) c[kRstWould]++;
                    }
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kRstErrors]++; }
        }

        public class RstHook
        {
            public static void ConsiderHook()
            {
                if (!ShortcutOn("rainstartcheap")) { RstCountWould(); ConsiderOrig(); return; }
                RstPass();
            }
            public static void ConsiderOrig() { } // receives SeasonsManager+WeatherManager.ConsiderCancellingSimInteractions's original body
        }
    }
}
