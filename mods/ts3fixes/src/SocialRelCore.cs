namespace Ts3Fixes
{
    // Game-independent rules of the social and relationship fixes (SocialRel.cs, docs/2026). Self-check: tools/selftest/socialrel.
    public static class SocialRelCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        // mutant: ["socialrel: base switch takes household Sims", "return on && (hhOn || !player);", "return on;"]
        // mutant: ["socialrel: hh switch alone acts", "return on && (hhOn || !player);", "return (on || hhOn) && (hhOn || !player);"]
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. ltrgainloss ----
        // The product of the three "gain" multipliers LongTermRelationship.UpdateLiking applies without a sign test.
        public static float GainFactor(bool nurturing, float nurturingMult, bool superNanny, float superNannyMult, bool roomSet, float roomSetMult)
        {
            // mutant: ["ltrgainloss: Super Nanny factor left out", "if (superNanny) f *= superNannyMult;", "if (superNanny) f *= 1f;"]
            float f = 1f;
            if (nurturing) f *= nurturingMult;
            if (superNanny) f *= superNannyMult;
            if (roomSet) f *= roomSetMult;
            return f;
        }

        // The change to hand to EA's UpdateLiking so that a loss comes out unscaled by the gain factor. A gain, a zero
        // change and a factor EA's multiplication cannot be undone for (0, negative, NaN, infinite) are left alone.
        public static float LossInput(float change, float gainFactor)
        {
            // mutant: ["ltrgainloss: a gain loses its multiplier", "if (!(change < 0f)) return change;", "if (false) return change;"]
            // mutant: ["ltrgainloss: a factor of 0 or less undone", "if (!(gainFactor > 0f) || float.IsInfinity(gainFactor) || gainFactor == 1f) return change;", "if (float.IsInfinity(gainFactor) || gainFactor == 1f) return change;"]
            // mutant: ["ltrgainloss: an infinite factor undone", "if (!(gainFactor > 0f) || float.IsInfinity(gainFactor) || gainFactor == 1f) return change;", "if (!(gainFactor > 0f) || gainFactor == 1f) return change;"]
            // mutant: ["ltrgainloss: the loss scaled twice", "return change / gainFactor;", "return change * gainFactor;"]
            if (!(change < 0f)) return change;
            if (!(gainFactor > 0f) || float.IsInfinity(gainFactor) || gainFactor == 1f) return change;
            return change / gainFactor;
        }

        // ---- 2. kissmakeupliking ----
        // The liking after Kiss And Make Up / Rebound Kiss forced the state: the liking the pair had, held inside the
        // state's own default range [min, max]. EA's roll stays when nothing was rolled or the range is not a range.
        public static float KissLiking(float before, float rolled, float min, float max)
        {
            // mutant: ["kissmakeupliking: clamps when nothing was rolled", "if (rolled == before || !(min <= max) || float.IsNaN(before)) return rolled;", "if (!(min <= max) || float.IsNaN(before)) return rolled;"]
            // mutant: ["kissmakeupliking: clamps into no range", "if (rolled == before || !(min <= max) || float.IsNaN(before)) return rolled;", "if (rolled == before || float.IsNaN(before)) return rolled;"]
            // mutant: ["kissmakeupliking: NaN before handed on", "if (rolled == before || !(min <= max) || float.IsNaN(before)) return rolled;", "if (rolled == before || !(min <= max)) return rolled;"]
            // mutant: ["kissmakeupliking: below the range kept", "return before < min ? min : before > max ? max : before;", "return before > max ? max : before;"]
            // mutant: ["kissmakeupliking: above the range kept", "return before < min ? min : before > max ? max : before;", "return before < min ? min : before;"]
            if (rolled == before || !(min <= max) || float.IsNaN(before)) return rolled;
            return before < min ? min : before > max ? max : before;
        }

        // ---- 3. petbffactor ----
        // FindAndRemoveBFF(actor, newBFF, isPetBFF: true) removes a BFF of `actor`: the actor has to be the pet.
        // mutant: ["petbffactor: a human BFF swapped", "return isPetBff && !actorIsPet && newBffIsPet;", "return !actorIsPet && newBffIsPet;"]
        // mutant: ["petbffactor: the pet first swapped", "return isPetBff && !actorIsPet && newBffIsPet;", "return isPetBff && newBffIsPet;"]
        // mutant: ["petbffactor: two humans swapped", "return isPetBff && !actorIsPet && newBffIsPet;", "return isPetBff && !actorIsPet;"]
        public static bool BffSwap(bool isPetBff, bool actorIsPet, bool newBffIsPet) { return isPetBff && !actorIsPet && newBffIsPet; }

        // ---- 4. stcdecayoffender ----
        // EA's ShortTermContext.DecayCurrentCommodityValue arithmetic.
        public static float Decayed(float value, float decayRate)
        {
            float num = 1f / decayRate;
            // mutant: ["stcdecayoffender: decays at 1 / rate itself", "if (value > num) value *= decayRate;", "if (value >= num) value *= decayRate;"]
            if (value > num) value *= decayRate;
            return value;
        }

        // The decayed value is written back under the Sim who is the perceived one now: only for a commodity that has a
        // perceived Sim (asymmetric) and only in EA's "still a context" branch (EA resets below 100).
        public static bool KeepOffender(bool asymmetric, bool hasPerceived, bool hasOther, float decayed)
        {
            // mutant: ["stcdecayoffender: a symmetric commodity kept", "return asymmetric && hasPerceived && hasOther && !(decayed < 100f);", "return hasPerceived && hasOther && !(decayed < 100f);"]
            // mutant: ["stcdecayoffender: kept with no perceived Sim", "return asymmetric && hasPerceived && hasOther && !(decayed < 100f);", "return asymmetric && hasOther && !(decayed < 100f);"]
            // mutant: ["stcdecayoffender: kept with no other Sim", "return asymmetric && hasPerceived && hasOther && !(decayed < 100f);", "return asymmetric && hasPerceived && !(decayed < 100f);"]
            // mutant: ["stcdecayoffender: kept below EA's reset at 100", "!(decayed < 100f);", "!(decayed < 50f);"]
            return asymmetric && hasPerceived && hasOther && !(decayed < 100f);
        }

        // ---- 5. contextswitchfun ----
        public const int kActorGain = 1, kTargetGain = 2, kActorLoss = 4, kTargetLoss = 8;

        // A snapshot taken by UpdateSimBeforeInteraction is used by the next UpdateSimAfterInteraction of the same
        // pair only while it is fresh (an interaction that never finished leaves one behind).
        // mutant: ["contextswitchfun: a snapshot from a later clock used", "return nowTicks >= takenTicks && nowTicks - takenTicks <= maxAgeTicks;", "return nowTicks - takenTicks <= maxAgeTicks;"]
        // mutant: ["contextswitchfun: a stale snapshot used", "return nowTicks >= takenTicks && nowTicks - takenTicks <= maxAgeTicks;", "return nowTicks >= takenTicks;"]
        // mutant: ["contextswitchfun: snapshot dropped at its max age", "nowTicks - takenTicks <= maxAgeTicks;", "nowTicks - takenTicks < maxAgeTicks;"]
        public static bool SnapFresh(long takenTicks, long nowTicks, long maxAgeTicks) { return nowTicks >= takenTicks && nowTicks - takenTicks <= maxAgeTicks; }

        // EA's three context-switch tests of Conversation.UpdateSimBeforeInteraction, with the values before the social
        // on one side and the values after it on the other (EA compares the values before with themselves).
        public static int FunFlags(bool intentionallyPositive, bool unintentionallyNegative, bool intentionallyNegative,
            bool oldPositive, bool newPositive, bool sameCommodityOrOldNeutral, float oldValue, float newValue, bool stcChanged)
        {
            // mutant: ["contextswitchfun: another commodity counts as grown", "bool grew = newValue > oldValue && sameCommodityOrOldNeutral && stcChanged;", "bool grew = newValue > oldValue && stcChanged;"]
            // mutant: ["contextswitchfun: grown inside one level", "bool grew = newValue > oldValue && sameCommodityOrOldNeutral && stcChanged;", "bool grew = newValue > oldValue && sameCommodityOrOldNeutral;"]
            // mutant: ["contextswitchfun: before against before (EA)", "((!oldPositive && newPositive) || grew)", "((!oldPositive && oldPositive) || grew)"]
            // mutant: ["contextswitchfun: a social gone wrong costs the target too", "f |= kActorLoss;", "f |= kActorLoss | kTargetLoss;"]
            // mutant: ["contextswitchfun: an insult turning the context negative ignored", "if (intentionallyNegative && ((oldPositive && !newPositive) || grew)) f |= kTargetLoss;", "if (intentionallyNegative && grew) f |= kTargetLoss;"]
            bool grew = newValue > oldValue && sameCommodityOrOldNeutral && stcChanged;
            int f = 0;
            if (intentionallyPositive && ((!oldPositive && newPositive) || grew)) f |= kActorGain | kTargetGain;
            if (unintentionallyNegative && ((oldPositive && !newPositive) || grew)) f |= kActorLoss;
            if (intentionallyNegative && ((oldPositive && !newPositive) || grew)) f |= kTargetLoss;
            return f;
        }

        // ---- 6. petbonushuman ----
        // The actor-trait pet acceptance bonuses (Animal Lover / Beloved Pet small, Raised By Wolves big) are for pet targets.
        public static bool StripPetBonus(bool targetHuman, bool animalLoverOrBelovedPet, bool raisedByWolves)
        {
            // mutant: ["petbonushuman: stripped for a pet target", "return targetHuman && (animalLoverOrBelovedPet || raisedByWolves);", "return animalLoverOrBelovedPet || raisedByWolves;"]
            // mutant: ["petbonushuman: Raised By Wolves kept", "return targetHuman && (animalLoverOrBelovedPet || raisedByWolves);", "return targetHuman && animalLoverOrBelovedPet;"]
            return targetHuman && (animalLoverOrBelovedPet || raisedByWolves);
        }

        // ---- 7. dislikeschildrenvisit ----
        // EA's own Dislikes Children test of SocialComponent.SocializeWithMultiplier.
        public static bool DislikesHolds(bool otherHuman, bool otherChildOrBelow, bool dislikesChildren, bool hasRelationship, float liking, bool sameHousehold)
        {
            // mutant: ["dislikeschildrenvisit: holds for the own household", "(!hasRelationship || liking < 20f) && !sameHousehold;", "(!hasRelationship || liking < 20f);"]
            // mutant: ["dislikeschildrenvisit: holds at liking 20", "(!hasRelationship || liking < 20f)", "(!hasRelationship || liking <= 20f)"]
            // mutant: ["dislikeschildrenvisit: holds for a teen or older", "return otherHuman && otherChildOrBelow && dislikesChildren", "return otherHuman && dislikesChildren"]
            return otherHuman && otherChildOrBelow && dislikesChildren && (!hasRelationship || liking < 20f) && !sameHousehold;
        }

        // The multiplier when the Dislikes Children zero is not overwritten by the party and visit branches: EA's tail
        // run from 0 (Social Butterfly lifts anything under 0.3, Inner Beauty sets its own value, which EA returned).
        public static float DislikesResult(bool innerBeauty, bool socialButterfly, float socialButterflyMult, float ea)
        {
            // mutant: ["dislikeschildrenvisit: Inner Beauty overwritten", "if (innerBeauty) return ea;", "if (false) return ea;"]
            // mutant: ["dislikeschildrenvisit: visit and party values kept (EA)", "return socialButterfly ? socialButterflyMult : 0f;", "return socialButterfly ? socialButterflyMult : ea;"]
            if (innerBeauty) return ea;
            return socialButterfly ? socialButterflyMult : 0f;
        }
    }
}
