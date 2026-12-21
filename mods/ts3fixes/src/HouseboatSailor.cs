using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.TuningValues;

namespace Ts3Fixes
{
    // houseboatsailor / houseboatsailorhh (tunings kHouseboatSailor / kHouseboatSailorHh, off by default; docs/2193). EA bug fix.
    //
    // Pregnancy.ApplyInitialMutationFactors [verified, decompiled + ilspycmd] forces the Sailor trait on a baby conceived on a
    // houseboat with RandomUtil.RandomChance(TraitTuning.kSailorChanceOfForcedTraitOnHouseboat). RandomChance compares a
    // 0-100 roll; the tuning is a 0-1 probability ("Range: 0-1.0; Chance of baby to have Sailor Trait if conceived on a
    // houseboat", shipped 0.3), so the 30 % chance is a 0.3 % one. Every other Sailor chance (seasickness, kraken) uses
    // RandomChance01.
    // Fix: EA's body runs first, unchanged. When its roll missed, a human pregnancy on a houseboat lot gets one more 0-1 roll
    // whose chance brings the total to the tuned value (HouseboatSailorCore.ExtraChance), and the hit calls EA's own
    // SetForcedBabyTrait(Sailor). Pets keep EA's roll (Sailor is a human trait). A forced trait already set, a tuning outside
    // (0, 1], or any error: EA's result. The forced trait is saved with the pregnancy, so household mothers need the hh switch.
    // Swapped only when kHouseboatSailor or kHouseboatSailorHh is True at load.
    // Counters: [11650] Sailor forced by the extra roll, [11651] of them for a household mother, [11652] extra rolls made,
    // [11653] errors (EA's result kept), [16255] would (switch off for the mother's scope: EA's roll missed on a houseboat,
    // EA's result kept).
    // Check: tools/selftest/houseboatsailor (HouseboatSailorCore).
    public static partial class Fixes
    {
        static void ApplyHouseboatSailor()
        {
            if (!Instantiator.kHouseboatSailor && !Instantiator.kHouseboatSailorHh) return;
            Patch(typeof(Pregnancy), "ApplyInitialMutationFactors", typeof(HbsHook), "MutHook", "MutOrig");
        }

        static void HbsAfter(Pregnancy p)
        {
            bool on = ShortcutOn("houseboatsailor"), hh = ShortcutOn("houseboatsailorhh");
            if (p == null || p.ForcedTrait != TraitNames.Unknown) return;  // EA hit, or another forced trait
            Sim mom = p.Mom;
            if (mom == null || mom.HasBeenDestroyed || !mom.IsHuman) return;
            Lot lot = mom.LotCurrent;
            if (lot == null || !lot.IsHouseboatLot()) return;
            bool player = IsPlayerSim(mom);
            float q = HouseboatSailorCore.ExtraChance(TraitTuning.kSailorChanceOfForcedTraitOnHouseboat);
            if (q <= 0f) return;
            if (!HouseboatSailorCore.Want(player, on, hh)) { PatchCounters()[16255]++; return; }  // would: EA's 0-100 roll kept
            PatchCounters()[11652]++;
            if (!RandomUtil.RandomChance01(q)) return;
            p.SetForcedBabyTrait(TraitNames.Sailor);
            PatchCounters()[11650]++;
            if (player) PatchCounters()[11651]++;
        }

        public class HbsHook
        {
            public void MutHook()
            {
                MutOrig();
                try { HbsAfter((object)this as Pregnancy); }
                catch (Exception) { PatchCounters()[11653]++; }
            }
            public void MutOrig() { }  // receives Pregnancy.ApplyInitialMutationFactors()'s original body
        }
    }
}
