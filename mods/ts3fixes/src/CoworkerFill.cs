using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // coworkerfill (tuning kCoworkerFill, ON by default, a hang guard on EA's own pick; docs/4803). EA's coworker pick loops end:
    // a candidate the career rejects is dropped instead of being drawn again forever.
    //
    // [verified, decompiled Occupation / Career / LawEnforcement / PrivateEye] Occupation.ChooseCoworkerFromSet loops
    // `while (candidateCoworkers.Count > 0)`: it draws a random candidate (a new List of all keys on every pass) and removes it
    // only when ShouldConsiderAsCoworker is true and AcquireOccupation fails. A candidate the career rejects stays in the set, so
    // a set where no candidate is both accepted and hired spins forever on the main thread (a hang). Career.AddCoworker's
    // other-locations stage fills the set from the workers of the career's other locations without calling
    // ShouldConsiderAsCoworker, and LawEnforcement.ShouldConsiderAsCoworker rejects an officer who already has a valid partner:
    // with two police stations, a set of partnered officers hangs the game. PrivateEye.AddNCoworkersToLocation has the same
    // shape (safe today: its candidates are unemployed Sims, which LawEnforcement accepts).
    // Fix: the same pick (uniform random, without replacement) over one list built once; every drawn candidate leaves the list,
    // accepted or not; EA's own ShouldConsiderAsCoworker, OccupationParametersForCoworker, AcquireOccupation and AddCoworker
    // decide and hire, and the caller's set loses the candidates that were tried, as EA's did for the failed ones.
    //
    // Counters: [42430] would: switch off at runtime, a pick set held only candidates EA's test rejects (its loop can only
    // spin), [42431] fixed: picks that dropped a rejected candidate and ended, [42432] errors, [42433] coworkers hired by the
    // fixed loops.
    // Check: CoworkerFillChecks.cs.
    public static partial class Fixes
    {
        const int kCwfWould = 42430, kCwfFixed = 42431, kCwfErrors = 42432, kCwfHired = 42433;
        const BindingFlags kCwfInst = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly MethodInfo sCwfConsider = typeof(Occupation).GetMethod("ShouldConsiderAsCoworker", kCwfInst, null, new Type[] { typeof(SimDescription) }, null);
        static readonly MethodInfo sCwfParams = typeof(Occupation).GetMethod("OccupationParametersForCoworker", kCwfInst, null, Type.EmptyTypes, null);

        static void ApplyCoworkerFill()
        {
            if (!ShortcutOn("coworkerfill")) return;
            if (sCwfConsider == null || sCwfParams == null) { AppliedLog().Add("tuned: kCoworkerFill on: Occupation coworker members MISSING"); return; }
            bool a = Patch(typeof(Occupation), "ChooseCoworkerFromSet", new Type[] { typeof(Dictionary<SimDescription, bool>) }, typeof(CwfHook), "ChooseHook", "ChooseOrig");
            bool b = Patch(typeof(PrivateEye), "AddNCoworkersToLocation", new Type[] { typeof(List<SimDescription>), typeof(CareerLocation), typeof(int) }, typeof(CwfPeHook), "AddNHook", "AddNOrig");
            AppliedLog().Add("tuned: kCoworkerFill on: Occupation.ChooseCoworkerFromSet, PrivateEye.AddNCoworkersToLocation " + (a && b ? "patched" : "MISSING"));
        }

        static bool CwfConsider(Occupation occ, SimDescription sd) { return (bool)sCwfConsider.Invoke(occ, new object[] { sd }); }

        // Pure (also used by the check): one pass of the fixed pick. accept[i]: EA's test, hire[i]: AcquireOccupation's answer,
        // order: the draw order. Returns the index hired, or -1 when the list runs out; `rejected` counts the dropped rejects.
        // EA's loop with the same draws never ends when no candidate is both accepted and hired and at least one is rejected.
        internal static int CwfPick(bool[] accept, bool[] hire, int[] order, out int rejected)
        {
            rejected = 0;
            foreach (int i in order)
            {
                if (!accept[i]) { rejected++; continue; }
                if (hire[i]) return i;
            }
            return -1;
        }

        // Would EA's loop spin for sure: every candidate is one its test rejects (switch off, read-only; the repro calls it too).
        public static bool CwfWouldSpin(Occupation occ, ICollection<SimDescription> set)
        {
            if (occ == null || set == null || set.Count == 0) return false;
            foreach (SimDescription sd in set)
                if (sd == null || CwfConsider(occ, sd)) return false;
            return true;
        }

        // The off path's test without EA's loop after it (EA's loop would hang on such a set): the forced repro's off arm.
        public static bool CwfProbe(Occupation occ, ICollection<SimDescription> set)
        {
            try
            {
                if (ShortcutOn("coworkerfill") || !CwfWouldSpin(occ, set)) return false;
                PatchCounters()[kCwfWould]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kCwfErrors]++; return false; }
        }

        public class CwfHook
        {
            public bool ChooseHook(Dictionary<SimDescription, bool> candidateCoworkers)
            {
                int[] c = PatchCounters();
                Occupation occ = (Occupation)(object)this;
                if (!ShortcutOn("coworkerfill"))
                {
                    try { if (CwfWouldSpin(occ, candidateCoworkers == null ? null : candidateCoworkers.Keys)) c[kCwfWould]++; }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kCwfErrors]++; }
                    return ChooseOrig(candidateCoworkers);
                }
                if (candidateCoworkers == null) return false;
                List<SimDescription> pool = new List<SimDescription>(candidateCoworkers.Keys);
                int rejected = 0;
                try
                {
                    while (pool.Count > 0)
                    {
                        SimDescription sd = RandomUtil.GetRandomObjectFromList(pool);
                        pool.Remove(sd);
                        if (!CwfConsider(occ, sd)) { rejected++; candidateCoworkers.Remove(sd); continue; }
                        AcquireOccupationParameters p = (AcquireOccupationParameters)sCwfParams.Invoke(occ, null);
                        if (sd.AcquireOccupation(p))
                        {
                            occ.AddCoworker(sd);
                            c[kCwfHired]++;
                            if (rejected > 0) c[kCwfFixed]++;
                            return true;
                        }
                        candidateCoworkers.Remove(sd);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCwfErrors]++; }
                if (rejected > 0) c[kCwfFixed]++;
                return false;
            }
            public bool ChooseOrig(Dictionary<SimDescription, bool> candidateCoworkers) { return false; } // the original
        }

        public class CwfPeHook
        {
            public int AddNHook(List<SimDescription> candidateCoworkers, CareerLocation location, int numToAdd)
            {
                int[] c = PatchCounters();
                Occupation career = location == null ? null : location.Career;
                if (!ShortcutOn("coworkerfill") || career == null || candidateCoworkers == null)
                {
                    try { if (career != null && numToAdd > 0 && CwfWouldSpin(career, candidateCoworkers)) c[kCwfWould]++; }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kCwfErrors]++; }
                    return AddNOrig(candidateCoworkers, location, numToAdd);
                }
                int rejected = 0;
                try
                {
                    while (candidateCoworkers.Count > 0 && numToAdd > 0)
                    {
                        SimDescription sd = RandomUtil.GetRandomObjectFromList(candidateCoworkers);
                        candidateCoworkers.Remove(sd);
                        if (!CwfConsider(career, sd)) { rejected++; continue; }
                        if (sd.AcquireOccupation(new AcquireOccupationParameters(location, false, true))) { numToAdd--; c[kCwfHired]++; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kCwfErrors]++; }
                if (rejected > 0) c[kCwfFixed]++;
                return numToAdd;
            }
            public int AddNOrig(List<SimDescription> candidateCoworkers, CareerLocation location, int numToAdd) { return numToAdd; } // the original
        }
    }
}
