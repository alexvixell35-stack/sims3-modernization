using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.SimIFace;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Pets;

namespace Ts3Fixes
{
    // petfoodtest (tuning kPetFoodTest, ON by default: exact speedup; docs/3301).
    //
    // [verified, decompiled PetFood.FeedPetGourmetFood.Definition.Test and PetBowl.FeedPet.GetCatDogToFeed] The test builds the
    // household's cat/dog list (Household.GetSimsOfType plus a new List) on every call and only then scans the lot's pet bowls for an
    // empty one; it answers true only when both hold. Both parts are read-only. With the switch on the hook scans the bowls first
    // (the same LotCurrent.GetObjects<PetBowl> EA uses) and answers EA's false without building the list when no bowl is empty;
    // otherwise EA's body runs unchanged. A null LotCurrent goes to EA's body (keeps EA's own behavior there). Same answer for every
    // Sim, so no household exemption is needed.
    //
    // Counters: [33410] answered early (no empty bowl), [33411] would (switch off), [33412] errors.
    // Check: PetFoodTestChecks.cs.
    public static partial class Fixes
    {
        const int kPftFast = 33410, kPftWould = 33411, kPftErrors = 33412;
        static readonly Type sPftDef = PftDef();

        static Type PftDef()
        {
            Type o = typeof(PetFood).GetNestedType("FeedPetGourmetFood", BindingFlags.Public | BindingFlags.NonPublic);
            return o == null ? null : o.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        }

        static void ApplyPetFoodTest()
        {
            if (!ShortcutOn("petfoodtest")) return;
            if (sPftDef == null) { AppliedLog().Add("petfoodtest: PetFood+FeedPetGourmetFood+Definition not found, not applied"); return; }
            Type def = sPftDef;
            Patch(def, "Test", new Type[] { typeof(Sim), typeof(PetFood), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() },
                typeof(PftHook), "TestHook", "TestOrig");
        }

        // Pure (also used by the check): EA's answer from its two parts.
        internal static bool PftEaRule(int pets, bool anyEmptyBowl) { return pets > 0 && anyEmptyBowl; }

        // EA's bowl scan: any bowl on the lot without food.
        internal static bool PftAnyEmptyBowl(Sim a)
        {
            PetBowl[] bowls = a.LotCurrent.GetObjects<PetBowl>();
            foreach (PetBowl b in bowls) if (!b.HasFood) return true;
            return false;
        }

        public class PftHook
        {
            public bool TestHook(Sim a, PetFood target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                int[] c = PatchCounters();
                try
                {
                    if (a != null && a.LotCurrent != null && !PftAnyEmptyBowl(a))
                    {
                        if (ShortcutOn("petfoodtest")) { c[kPftFast]++; return false; }
                        c[kPftWould]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kPftErrors]++; }
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, PetFood target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives PetFood+FeedPetGourmetFood+Definition.Test's original body
        }
    }
}
