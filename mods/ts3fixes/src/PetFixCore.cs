using System;

namespace Ts3Fixes
{
    // Game-independent rules of the pet fixes (PetFix.cs, docs/2038). Self-check: tools/selftest/petfix.
    public static class PetFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // EA's RandomChance01 (a 0-1 chance) and RandomChance (a percent) as probabilities.
        public static float P01(float chance) { return chance >= 1f ? 1f : chance > 0f ? chance : 0f; }
        public static float Pct(float chance) { return P01(chance / 100f); }

        // ---- 1. horsethrowrider ----
        public const int kThrowEa = 0, kThrowUntrained = 1, kThrowOrnery = 2;

        // EA's branch order in BeingRiddenPosture.OnHorseMoodChanged: Untrained, else Ornery (MeanPet), else the rest.
        public static int ThrowBranch(bool untrained, bool mean) { return untrained ? kThrowUntrained : mean ? kThrowOrnery : kThrowEa; }

        // The fixed chance that one mood change throws the rider: Untrained reads the liking ("LTR below which an untrained
        // horse has a chance to throw a rider") and the percent chance; Ornery its own mood threshold and 0-1 chance.
        // EA's comparison (<=) is kept. -1 = EA's own branch.
        public static float FixThrowP(int branch, float liking, int mood, float untrainedLtr, float untrainedPct, int orneryMood, float orneryChance01)
        {
            if (branch == kThrowUntrained) return liking <= untrainedLtr ? Pct(untrainedPct) : 0f;
            if (branch == kThrowOrnery) return mood <= orneryMood ? P01(orneryChance01) : 0f;
            return -1f;
        }

        // ---- 2. horsemountltr ----
        // EA's refusal test in Sim.Mount.Run for a threshold.
        public static bool MountRejects(bool hasRel, float liking, float threshold)
        {
            return (!hasRel && threshold > 0f) || (hasRel && liking < threshold);
        }

        // The saddle threshold is handed the mount value only when that changes EA's answer.
        public static bool MountSwap(bool hasRel, float liking, float saddleThreshold, float mountThreshold)
        {
            return !MountRejects(hasRel, liking, saddleThreshold) && MountRejects(hasRel, liking, mountThreshold);
        }

        // ---- 3. horsesleepspot ----
        // EA's first test in CheckForChangeOfFavoriteSleepingSpot: the spot offered is the favourite already.
        public static bool SameSpot(bool objGiven, bool objIsFavourite, bool favouriteObjNull, bool posValid, bool posIsFavourite)
        {
            return (objGiven && objIsFavourite) || (favouriteObjNull && posValid && posIsFavourite);
        }

        // A favourite position EA's dog branch gave a horse: no favourite object, a valid position equal to a bed's.
        public static bool BedSpot(bool favouriteObjNull, bool posValid, bool onABed) { return favouriteObjNull && posValid && onABed; }

        // ---- 4. shoostrayroute ----
        // EA's Run returns false only when the route fails; its kRouteRadius comment says the shoo still occurs then.
        // Not after a cancel, and not when the stray is gone.
        public static bool ShooAnyway(bool eaResult, bool cancelled, bool targetGone) { return !eaResult && !cancelled && !targetGone; }

        // ---- 5. littledoggreet / 6. littledoggrowl ----
        public const int kOther = 0, kDog = 1, kCat = 2, kHorse = 3, kLittleDog = 4;

        // The liking a pet needs to greet a visitor (RunPetGreetBehavior with considerLtr). EA has no LittleDog case (0).
        public static float GreetLtr(int species, float dog, float cat, float horse, bool fixLittleDog)
        {
            switch (species)
            {
                case kDog: return dog;
                case kCat: return cat;
                case kHorse: return horse;
                case kLittleDog: return fixLittleDog ? dog : 0f;
            }
            return 0f;
        }

        // The aggressive pet's answer to Let Sniff Hand at a low liking (LetSniffHandProcAfter). EA has no LittleDog case.
        public static string AggroSocial(int species, bool fixLittleDog)
        {
            switch (species)
            {
                case kCat: return "Cat Hiss";
                case kDog: return "Growl At";
                case kHorse: return "Stamp At";
                case kLittleDog: return fixLittleDog ? "Growl At" : "";
            }
            return "";
        }

        // ---- 7. litterboxnausea ----
        // EatFromLitterBox.Run rolls RandomChance(kChanceNauseousFromEat + multiplier); its siblings multiply. The value
        // handed to EA's sum so that it gives chance * multiplier.
        public static float LitterAddend(float chance, float mult) { return chance * (mult - 1f); }

        // ---- 9. lazyracing ----
        // The Lazy share of the Racing gain modifier is 1 - LazyPetRacingSkillMultiplier. EA subtracts it on the trait
        // path (AddTraitSkillGainModifiers) and again on the skill path (Racing.OnSkillAddition).
        public static float LazyShare(float multiplier) { return 1f - multiplier; }

        static bool Near(float a, float b) { return Math.Abs(a - b) < 0.0001f; }

        // Before EA's OnSkillAddition: the table holds exactly the trait path's share, so EA's subtraction is the second one.
        public static bool LazyShareHeld(float before, float share) { return share > 0f && Near(before, -share); }

        // A Lazy horse that learned Racing before the fix: exactly both shares.
        public static bool LazyDoubled(float value, float share) { return share > 0f && Near(value, -2f * share); }

        // EA's Skill.ComputeSkillGainMod tail: the sum is held at -1, the gain factor is 1 + sum.
        public static float GainFactor(float sum) { return 1f + (sum < -1f ? -1f : sum); }
    }
}
