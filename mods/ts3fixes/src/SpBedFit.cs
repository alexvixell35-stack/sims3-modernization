using System;
using System.Reflection;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // spbedfit (tuning kSpBedFit, ON by default, logic fix; docs/4003).
    //
    // [verified, decompiled MoveToLargerHouse / MoveToSmallerHouse / Lot.GetLotMetrics] The two story actions pick their
    // household with IsInLittleHouse (bed spots < household.SimDescriptions.Count) and IsInBigHouse (bed spots > that
    // count). BedCount sums IBed.NumberOfSpots(); a crib is not an IBed, and babies and toddlers sleep in cribs. So:
    //  - a household whose babies or toddlers have cribs but no bed of their own counts as "in a little house": a birth
    //    alone makes the family a candidate to move to a larger home, although every Sim who sleeps in a bed has one;
    //  - one spare bed spot (a guest bed, a double bed for one Sim) makes a household "in a big house", and a family
    //    that just moved to a larger lot (MoveToLargerHouse takes any lot with more spots) is at once a candidate to move
    //    back down: the two actions can trade the same household back and forth.
    // Fix: IsInLittleHouse counts only the members who sleep in a bed (child and older) against the bed spots;
    // IsInBigHouse asks for kBfSpare (2) spare spots over the whole household (babies and toddlers counted, they will need a
    // bed, and MoveToSmallerHouse's target check counts them too). Same lot tests as EA (no dorms, no apartments). The lot
    // choice and Execute stay EA's. No EA tuning value changes; kBfSpare is this fix's own constant.
    // Third-party: simler90's core mod replaces MoveToSmallerHouse.IsInBigHouse with its own rule; when its assembly is the
    // loaded one, that method is not swapped (only IsInLittleHouse, the same IL in both, is fixed).
    //
    // Counters: [37630] would (the fixed answer differs from EA's, runtime switch off: EA's kept), [37631] little-house answers
    // changed, [37632] big-house answers changed, [37633] errors (EA's answer). Check: SpBedFitChecks.cs.
    public static partial class Fixes
    {
        const int kBfWould = 37630, kBfLittle = 37631, kBfBig = 37632, kBfErrors = 37633, kBfSpare = 2;
        static readonly Type sBfLarger = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MoveToLargerHouse");
        static readonly Type sBfSmaller = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MoveToSmallerHouse");
        static bool sBfBigSwapped;

        // Is the loaded gameplay assembly simler90's core mod (it references simler90Extras)?
        static bool BfSimler()
        {
            foreach (AssemblyName an in typeof(StoryAction).Assembly.GetReferencedAssemblies()) if (an.Name == "simler90Extras") return true;
            return false;
        }

        static void ApplySpBedFit()
        {
            if (!ShortcutOn("spbedfit")) return;
            if (sBfLarger == null || sBfSmaller == null) { AppliedLog().Add("spbedfit: not found: MoveToLargerHouse / MoveToSmallerHouse"); return; }
            Patch(sBfLarger, "IsInLittleHouse", null, typeof(BfHook), "LittleHook", "LittleOrig");
            if (BfSimler()) { AppliedLog().Add("spbedfit: simler90's core mod replaces MoveToSmallerHouse.IsInBigHouse; left as the mod has it"); return; }
            Patch(sBfSmaller, "IsInBigHouse", null, typeof(BfHook), "BigHook", "BigOrig");
            sBfBigSwapped = true;
        }

        // Pure: the fixed rules. sleepers = members child and older; members = all of household.SimDescriptions (humans).
        internal static bool BfLittle(int beds, int sleepers) { return beds < sleepers; }
        internal static bool BfBig(int beds, int members) { return beds >= members + kBfSpare; }

        // EA's lot test and the counts; false when EA's own test rules the household out.
        static bool BfCounts(Household h, out int beds, out int sleepers, out int members)
        {
            beds = sleepers = members = 0;
            Lot home = h == null ? null : h.LotHome;
            if (home == null || home.IsDormitoryLot || home.IsApartmentLot) return false;
            Lot.LotMetrics m = default(Lot.LotMetrics);
            home.GetLotMetrics(ref m);
            beds = m.BedCount;
            foreach (SimDescription sd in h.SimDescriptions)
            {
                if (sd == null) continue;
                members++;
                if (sd.ChildOrAbove) sleepers++;
            }
            return true;
        }

        static bool BfAnswer(bool ea, bool fixd, int slot)
        {
            if (fixd == ea) return ea;
            int[] c = PatchCounters();
            if (!ShortcutOn("spbedfit")) { c[kBfWould]++; return ea; } // switch flipped off after load: EA's answer kept
            c[slot]++;
            return fixd;
        }

        public class BfHook
        {
            public static bool LittleHook(Household household)
            {
                bool ea = LittleOrig(household);
                try
                {
                    int beds, sleepers, members;
                    if (!BfCounts(household, out beds, out sleepers, out members)) return ea;
                    return BfAnswer(ea, BfLittle(beds, sleepers), kBfLittle);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBfErrors]++; }
                return ea;
            }
            public static bool LittleOrig(Household household) { return false; } // the original

            public static bool BigHook(Household household)
            {
                bool ea = BigOrig(household);
                try
                {
                    int beds, sleepers, members;
                    if (!BfCounts(household, out beds, out sleepers, out members)) return ea;
                    return BfAnswer(ea, BfBig(beds, members), kBfBig);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBfErrors]++; }
                return ea;
            }
            public static bool BigOrig(Household household) { return false; } // the original
        }
    }
}
