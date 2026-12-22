namespace Ts3Fixes
{
    // Game-independent rules of the social and relationship fixes (SocialRel.cs, docs/2026). Self-check: tools/selftest/socialrel.
    public static class SocialRelCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. ltrgainloss ----
        // The product of the three "gain" multipliers LongTermRelationship.UpdateLiking applies without a sign test.
        public static float GainFactor(bool nurturing, float nurturingMult, bool superNanny, float superNannyMult, bool roomSet, float roomSetMult)
        {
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
            if (!(change < 0f)) return change;
            if (!(gainFactor > 0f) || float.IsInfinity(gainFactor) || gainFactor == 1f) return change;
            return change / gainFactor;
        }

        // ---- 2. kissmakeupliking ----
        // The liking after Kiss And Make Up / Rebound Kiss forced the state: the liking the pair had, held inside the
        // state's own default range [min, max]. EA's roll stays when nothing was rolled or the range is not a range.
        public static float KissLiking(float before, float rolled, float min, float max)
        {
            if (rolled == before || !(min <= max) || float.IsNaN(before)) return rolled;
            return before < min ? min : before > max ? max : before;
        }

        // ---- 2b. kissmakeupkeep ----
        // What the hook does with a pair in a state that makes them partners (EA's SetsPartner): 0 the installed callback,
        // 1 no forced state, 2 would (switch off). Only on EA's own body: the gameplay core mod's leaves such pairs alone itself.
        public static int KissKeep(bool eaBody, bool partners, bool on) { return !eaBody || !partners ? 0 : on ? 1 : 2; }

        // ---- 3. petbffactor ----
        // FindAndRemoveBFF(actor, newBFF, isPetBFF: true) removes a BFF of `actor`: the actor has to be the pet.
        public static bool BffSwap(bool isPetBff, bool actorIsPet, bool newBffIsPet) { return isPetBff && !actorIsPet && newBffIsPet; }

        // ---- 4. stcdecayoffender ----
        // EA's ShortTermContext.DecayCurrentCommodityValue arithmetic.
        public static float Decayed(float value, float decayRate)
        {
            float num = 1f / decayRate;
            if (value > num) value *= decayRate;
            return value;
        }

        // The decayed value is written back under the Sim who is the perceived one now: only for a commodity that has a
        // perceived Sim (asymmetric) and only in EA's "still a context" branch (EA resets below 100).
        public static bool KeepOffender(bool asymmetric, bool hasPerceived, bool hasOther, float decayed)
        {
            return asymmetric && hasPerceived && hasOther && !(decayed < 100f);
        }

        // ---- 5. contextswitchfun ----
        public const int kActorGain = 1, kTargetGain = 2, kActorLoss = 4, kTargetLoss = 8;

        // A snapshot taken by UpdateSimBeforeInteraction is used by the next UpdateSimAfterInteraction of the same
        // pair only while it is fresh (an interaction that never finished leaves one behind).
        public static bool SnapFresh(long takenTicks, long nowTicks, long maxAgeTicks) { return nowTicks >= takenTicks && nowTicks - takenTicks <= maxAgeTicks; }

        // EA's three context-switch tests of Conversation.UpdateSimBeforeInteraction, with the values before the social
        // on one side and the values after it on the other (EA compares the values before with themselves).
        public static int FunFlags(bool intentionallyPositive, bool unintentionallyNegative, bool intentionallyNegative,
            bool oldPositive, bool newPositive, bool sameCommodityOrOldNeutral, float oldValue, float newValue, bool stcChanged)
        {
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
            return targetHuman && (animalLoverOrBelovedPet || raisedByWolves);
        }

        // ---- 7. dislikeschildrenvisit ----
        // EA's own Dislikes Children test of SocialComponent.SocializeWithMultiplier.
        public static bool DislikesHolds(bool otherHuman, bool otherChildOrBelow, bool dislikesChildren, bool hasRelationship, float liking, bool sameHousehold)
        {
            return otherHuman && otherChildOrBelow && dislikesChildren && (!hasRelationship || liking < 20f) && !sameHousehold;
        }

        // The multiplier when the Dislikes Children zero is not overwritten by the party and visit branches: EA's tail
        // run from 0 (Social Butterfly lifts anything under 0.3, Inner Beauty sets its own value, which EA returned).
        public static float DislikesResult(bool innerBeauty, bool socialButterfly, float socialButterflyMult, float ea)
        {
            if (innerBeauty) return ea;
            return socialButterfly ? socialButterflyMult : 0f;
        }
    }
}
