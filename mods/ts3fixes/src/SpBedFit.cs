using System;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.StoryProgression;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // spbedfit (tuning kSpBedFit, ON by default, logic fix; docs/4003).
    //
    // [verified, decompiled MoveToLargerHouse / Lot.GetLotMetrics / PutChildInCrib] MoveToLargerHouse picks its household
    // with IsInLittleHouse (BedCount < household.SimDescriptions.Count). BedCount sums IBed.NumberOfSpots(); a crib is not an
    // IBed, and babies and toddlers sleep in cribs (one each, ICrib.IsEmpty). So a household whose babies or toddlers have
    // cribs counts as "in a little house": a birth alone makes the family a candidate to move to a larger home, although
    // every member has a place to sleep.
    // Fix: IsInLittleHouse compares EA's own counts, bed spots plus cribs on the home lot, against all members, with EA's
    // operator and no margin. Same lot tests as EA (no dorms, no apartments). The lot choice and Execute stay EA's, and
    // MoveToSmallerHouse.IsInBigHouse is not touched. No EA tuning value changes; this fix adds no constant of its own.
    //
    // Counters: [37630] would (the fixed answer differs from EA's, runtime switch off: EA's kept), [37631] little-house answers
    // changed, [37632] unused (reserved), [37633] errors (EA's answer). Check: SpBedFitChecks.cs.
    public static partial class Fixes
    {
        const int kBfWould = 37630, kBfLittle = 37631, kBfErrors = 37633;
        static readonly Type sBfLarger = typeof(StoryAction).Assembly.GetType("Sims3.Gameplay.StoryProgression.MoveToLargerHouse");

        static void ApplySpBedFit()
        {
            if (!ShortcutOn("spbedfit")) return;
            if (sBfLarger == null) { AppliedLog().Add("spbedfit: not found: MoveToLargerHouse"); return; }
            Patch(sBfLarger, "IsInLittleHouse", null, typeof(BfHook), "LittleHook", "LittleOrig");
        }

        // Pure: the fixed rule. spots = bed spots + cribs on the home lot; members = household.SimDescriptions.Count.
        internal static bool BfLittle(int spots, int members) { return spots < members; }

        // EA's lot test and the counts; false when EA's own test rules the household out.
        static bool BfCounts(Household h, out int beds, out int cribs, out int members)
        {
            beds = cribs = members = 0;
            Lot home = h == null ? null : h.LotHome;
            if (home == null || home.IsDormitoryLot || home.IsApartmentLot) return false;
            Lot.LotMetrics m = default(Lot.LotMetrics);
            home.GetLotMetrics(ref m);
            beds = m.BedCount;
            cribs = (int)home.CountObjects<ICrib>();
            members = h.SimDescriptions.Count;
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
                    int beds, cribs, members;
                    if (!BfCounts(household, out beds, out cribs, out members)) return ea;
                    return BfAnswer(ea, BfLittle(beds + cribs, members), kBfLittle);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kBfErrors]++; }
                return ea;
            }
            public static bool LittleOrig(Household household) { return false; } // the original
        }
    }
}
