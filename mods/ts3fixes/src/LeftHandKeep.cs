using System;
using Sims3.Gameplay.CAS;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // lefthandkeep (kLeftHandKeep, ON, docs/7101): a Sim stays left-handed, right-handed or both after Create-a-Sim. [verified, decompiled]
    // EA gives each new Sim a hand (30% left, 60% right, 10% both) and saves it. An accepted Create-a-Sim or a visit to the stylist ends in
    // UpdateFromOutfit, which copies age, gender and species from the outfit over the whole flags, and the hand is gone.
    // Fix: the hand from before is put back if EA's method left none. A hand that comes with the outfit wins. Nothing else is touched.
    // Sims that lost it before stay as they are. [120431] would, [120432] fixed, [120433] errors.
    public static partial class Fixes
    {
        const int kLhkWould = 120431, kLhkErrors = 120433;

        static void ApplyLeftHandKeep()
        {
            if (ShortcutOn("lefthandkeep")) Patch(typeof(SimDescription), "UpdateFromOutfit", new Type[] { typeof(OutfitCategories) }, typeof(LhkHook), "UpdateHook", "UpdateOrig");
        }

        // Pure (also used by the check): EA's method took the hand away.
        internal static bool LhkLost(CASAgeGenderFlags before, CASAgeGenderFlags after) { return before != 0 && after == 0; }

        public class LhkHook
        {
            public void UpdateHook(OutfitCategories sourceCategory)
            {
                SimDescription me = (SimDescription)(object)this;
                CASAgeGenderFlags hand = me.Handedness;
                UpdateOrig(sourceCategory);
                try { if (LhkLost(hand, me.Handedness) && PcAct("lefthandkeep", kLhkWould)) me.Handedness = hand; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLhkErrors]++; }
            }
            public void UpdateOrig(OutfitCategories sourceCategory) { }
        }
    }
}
