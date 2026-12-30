using System;

namespace Ts3Fixes
{
    // Game-independent rules of the pet fixes (PetFix.cs, docs/2038). Self-check: tools/selftest/petfix.
    public static class PetFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        // mutant: ["petfix: base switch takes household Sims", "return on && (hhOn || !player);", "return on;"]
        // mutant: ["petfix: hh switch alone acts", "return on && (hhOn || !player);", "return (on || hhOn) && (hhOn || !player);"]
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // EA's RandomChance01 (a 0-1 chance) and RandomChance (a percent) as probabilities.
        // mutant: ["petfix: a 0-1 chance not held at 1", "return chance >= 1f ? 1f : chance > 0f ? chance : 0f;", "return chance > 0f ? chance : 0f;"]
        // mutant: ["petfix: a percent read as 0-1", "return P01(chance / 100f);", "return P01(chance);"]
        public static float P01(float chance) { return chance >= 1f ? 1f : chance > 0f ? chance : 0f; }
        public static float Pct(float chance) { return P01(chance / 100f); }

        // ---- 1. horsethrowrider ----
        public const int kThrowEa = 0, kThrowUntrained = 1, kThrowOrnery = 2;

        // EA's branch order in BeingRiddenPosture.OnHorseMoodChanged: Untrained, else Ornery (MeanPet), else the rest.
        // mutant: ["horsethrowrider: Ornery before Untrained", "return untrained ? kThrowUntrained : mean ? kThrowOrnery : kThrowEa;", "return mean ? kThrowOrnery : untrained ? kThrowUntrained : kThrowEa;"]
        public static int ThrowBranch(bool untrained, bool mean) { return untrained ? kThrowUntrained : mean ? kThrowOrnery : kThrowEa; }

        // The fixed chance that one mood change throws the rider: Untrained reads the liking ("LTR below which an untrained
        // horse has a chance to throw a rider") and the percent chance; Ornery its own mood threshold and 0-1 chance.
        // EA's comparison (<=) is kept. -1 = EA's own branch.
        public static float FixThrowP(int branch, float liking, int mood, float untrainedLtr, float untrainedPct, int orneryMood, float orneryChance01)
        {
            // mutant: ["horsethrowrider: untrained reads the mood (EA)", "return liking <= untrainedLtr ? Pct(untrainedPct) : 0f;", "return mood <= untrainedLtr ? Pct(untrainedPct) : 0f;"]
            // mutant: ["horsethrowrider: untrained threshold strict", "return liking <= untrainedLtr ? Pct(untrainedPct) : 0f;", "return liking < untrainedLtr ? Pct(untrainedPct) : 0f;"]
            // mutant: ["horsethrowrider: Ornery gated back to -30 (EA)", "return mood <= orneryMood ? P01(orneryChance01) : 0f;", "return mood <= -30 ? P01(orneryChance01) : 0f;"]
            // mutant: ["horsethrowrider: other horses get a fixed chance", "return -1f;", "return 0f;"]
            if (branch == kThrowUntrained) return liking <= untrainedLtr ? Pct(untrainedPct) : 0f;
            if (branch == kThrowOrnery) return mood <= orneryMood ? P01(orneryChance01) : 0f;
            return -1f;
        }

        // ---- 2. horsemountltr ----
        // EA's refusal test in Sim.Mount.Run for a threshold.
        public static bool MountRejects(bool hasRel, float liking, float threshold)
        {
            // mutant: ["horsemountltr: refusal at the threshold itself", "(hasRel && liking < threshold)", "(hasRel && liking <= threshold)"]
            return (!hasRel && threshold > 0f) || (hasRel && liking < threshold);
        }

        // The saddle threshold is handed the mount value only when that changes EA's answer.
        public static bool MountSwap(bool hasRel, float liking, float saddleThreshold, float mountThreshold)
        {
            // mutant: ["horsemountltr: swapped when EA refuses already", "return !MountRejects(hasRel, liking, saddleThreshold) && ", "return "]
            return !MountRejects(hasRel, liking, saddleThreshold) && MountRejects(hasRel, liking, mountThreshold);
        }

        // ---- 3. horsesleepspot ----
        // EA's first test in CheckForChangeOfFavoriteSleepingSpot: the spot offered is the favourite already.
        public static bool SameSpot(bool objGiven, bool objIsFavourite, bool favouriteObjNull, bool posValid, bool posIsFavourite)
        {
            // mutant: ["horsesleepspot: an invalid position counts as the favourite", "(favouriteObjNull && posValid && posIsFavourite)", "(favouriteObjNull && posIsFavourite)"]
            return (objGiven && objIsFavourite) || (favouriteObjNull && posValid && posIsFavourite);
        }

        // A favourite position EA's dog branch gave a horse: no favourite object, a valid position equal to a bed's.
        // mutant: ["horsesleepspot: a favourite object cleared too", "return favouriteObjNull && posValid && onABed;", "return posValid && onABed;"]
        // mutant: ["horsesleepspot: a spot off any bed cleared", "return favouriteObjNull && posValid && onABed;", "return favouriteObjNull && posValid;"]
        public static bool BedSpot(bool favouriteObjNull, bool posValid, bool onABed) { return favouriteObjNull && posValid && onABed; }

        // ---- 4. shoostrayroute ----
        // EA's Run returns false only when the route fails; its kRouteRadius comment says the shoo still occurs then.
        // Not after a cancel, and not when the stray is gone.
        // mutant: ["shoostrayroute: shoo after a cancel", "return !eaResult && !cancelled && !targetGone;", "return !eaResult && !targetGone;"]
        // mutant: ["shoostrayroute: shoo a stray that is gone", "return !eaResult && !cancelled && !targetGone;", "return !eaResult && !cancelled;"]
        // mutant: ["shoostrayroute: shoo again after EA's success", "return !eaResult && !cancelled && !targetGone;", "return !cancelled && !targetGone;"]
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
                // mutant: ["littledoggreet: fix without its switch", "case kLittleDog: return fixLittleDog ? dog : 0f;", "case kLittleDog: return dog;"]
                // mutant: ["littledoggreet: the cat threshold", "case kLittleDog: return fixLittleDog ? dog : 0f;", "case kLittleDog: return fixLittleDog ? cat : 0f;"]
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
                // mutant: ["littledoggrowl: fix without its switch", "case kLittleDog: return fixLittleDog ? \"Growl At\" : \"\";", "case kLittleDog: return \"Growl At\";"]
                case kLittleDog: return fixLittleDog ? "Growl At" : "";
            }
            return "";
        }

        // ---- 7. litterboxnausea ----
        // EatFromLitterBox.Run rolls RandomChance(kChanceNauseousFromEat + multiplier); its siblings multiply. The value
        // handed to EA's sum so that it gives chance * multiplier.
        // mutant: ["litterboxnausea: EA's sum (chance + multiplier)", "return chance * (mult - 1f);", "return mult;"]
        public static float LitterAddend(float chance, float mult) { return chance * (mult - 1f); }

        // ---- 9. lazyracing ----
        // The Lazy share of the Racing gain modifier is 1 - LazyPetRacingSkillMultiplier. EA subtracts it on the trait
        // path (AddTraitSkillGainModifiers) and again on the skill path (Racing.OnSkillAddition).
        public static float LazyShare(float multiplier) { return 1f - multiplier; }

        static bool Near(float a, float b) { return Math.Abs(a - b) < 0.0001f; }

        // Before EA's OnSkillAddition: the table holds exactly the trait path's share, so EA's subtraction is the second one.
        // mutant: ["lazyracing: a zero share counts as held", "return share > 0f && Near(before, -share);", "return Near(before, -share);"]
        public static bool LazyShareHeld(float before, float share) { return share > 0f && Near(before, -share); }

        // A Lazy horse that learned Racing before the fix: exactly both shares.
        // mutant: ["lazyracing: one share counts as doubled", "return share > 0f && Near(value, -2f * share);", "return share > 0f && Near(value, -share);"]
        public static bool LazyDoubled(float value, float share) { return share > 0f && Near(value, -2f * share); }

        // EA's Skill.ComputeSkillGainMod tail: the sum is held at -1, the gain factor is 1 + sum.
        // mutant: ["lazyracing: sum not held at -1", "return 1f + (sum < -1f ? -1f : sum);", "return 1f + sum;"]
        public static float GainFactor(float sum) { return 1f + (sum < -1f ? -1f : sum); }
    }
}
