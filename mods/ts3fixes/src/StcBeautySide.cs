using System;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // stcbeautyside (tuning kStcBeautySide, OFF by default: intent not provable; docs/3006).
    //
    // [verified, decompiled Sims3.Gameplay.Socializing.ShortTermContext.Update(SimDescription perceivedSim,
    // SimDescription perceivingSim, CommodityTypes, float)] In the Amorous case three multipliers scale the update. Two
    // read the perceived Sim (Don Juan reputation, Irresistible trait: "this Sim is more attractive"); the genie wish
    // "Beauty" (hidden trait WishedForBeauty, OccultGenie.kStcUpdateMultiplerForAmorousContextsFromWishForBeauty) reads
    // the perceiving Sim. RISK: the tuning comment ("If sims has wish for beauty and he/she has an STC update in Amorous
    // context") can be read either way, so this stays off.
    // Fix (switch on): the Beauty multiplier follows the perceived Sim like its two siblings. EA's body runs unchanged with
    // the amount pre-scaled: when only the perceiving Sim has the trait the amount is divided by the multiplier (EA then
    // multiplies it back), when only the perceived Sim has it the amount is multiplied. Both or neither: unchanged. A
    // multiplier of 0 or not finite is left to EA (no fix possible by pre-scaling).
    //
    // Counters: [31644] would (Amorous update where exactly one Sim has the Beauty wish, runtime switch off), [31645] fixed
    // (amount moved to the perceived side), [31646] errors. Check: StcBeautySideChecks.cs.
    public static partial class Fixes
    {
        const int kSbsWould = 31644, kSbsFixed = 31645, kSbsErrors = 31646;

        static void ApplyStcBeautySide()
        {
            if (!ShortcutOn("stcbeautyside")) return;
            Patch(typeof(ShortTermContext), "Update", new Type[] { typeof(SimDescription), typeof(SimDescription), typeof(CommodityTypes), typeof(float) },
                typeof(SbsHook), "UpdateHook", "UpdateOrig");
        }

        // Pure (also used by the check): the amount handed to EA's body so that its WishedForBeauty step (which reads the
        // perceiving Sim) ends at the result for the perceived Sim. m = EA's multiplier.
        internal static float SbsAmount(float amount, bool perceivedHas, bool perceivingHas, float m)
        {
            if (perceivedHas == perceivingHas || m == 0f || float.IsNaN(m) || float.IsInfinity(m)) return amount;
            return perceivingHas ? amount / m : amount * m;
        }

        public class SbsHook
        {
            public void UpdateHook(SimDescription perceivedSim, SimDescription perceivingSim, CommodityTypes commodity, float amount)
            {
                if (commodity == CommodityTypes.Amorous && amount != 0f && perceivedSim != null && perceivingSim != null)
                {
                    int[] c = PatchCounters();
                    try
                    {
                        bool a = perceivedSim.HasTrait(TraitNames.WishedForBeauty), b = perceivingSim.HasTrait(TraitNames.WishedForBeauty);
                        if (a != b)
                        {
                            if (!ShortcutOn("stcbeautyside")) c[kSbsWould]++;
                            else
                            {
                                float m = OccultGenie.kStcUpdateMultiplerForAmorousContextsFromWishForBeauty, n = SbsAmount(amount, a, b, m);
                                if (n != amount) { amount = n; c[kSbsFixed]++; }
                            }
                        }
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kSbsErrors]++; }
                }
                UpdateOrig(perceivedSim, perceivingSim, commodity, amount);
            }
            public void UpdateOrig(SimDescription perceivedSim, SimDescription perceivingSim, CommodityTypes commodity, float amount) { } // receives ShortTermContext.Update's original body
        }
    }
}
