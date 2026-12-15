namespace Ts3Fixes
{
    // Game-independent rules of RewardFix1215.cs (docs/2056). Self-check: tools/selftest/rwdfix1215.
    public static class RewardFix1215Core
    {
        // officeheroboth: EA's UpdateLiking scales by the Office Hero multiplier only when Sim A is the hero and has B as a
        // coworker. This is the factor the hook adds for the case EA misses: B is the hero and has A as a coworker, and
        // EA's own A-side rule did not fire (a pair of heroes still gets one multiplier, as EA gives). Same sign rule as EA:
        // a gain takes the multiplier, a loss the loss multiplier. 1 = leave the change alone.
        public static float HeroFactor(float change, bool aRuleFires, bool bIsHeroWithA, float gainMult, float lossMult)
        {
            if (aRuleFires || !bIsHeroWithA || change == 0f || float.IsNaN(change)) return 1f;
            return change > 0f ? gainMult : lossMult;
        }

        // rewardrefund: after EA's RemoveElement refunded a reward trait through IncrementLifetimeHappiness (doubled under Happily
        // Ever After, and added to the lifetime total too), the spendable points are the old ones plus the trait's Score once.
        public static float Spendable(float before, int score) { return before + score; }

        // True when EA's refund ran (lifetime or spendable moved), so the hook has something to put right.
        public static bool Refunded(float lifeBefore, float lifeAfter, float spendBefore, float spendAfter)
        {
            return lifeAfter != lifeBefore || spendAfter != spendBefore;
        }

        // longdistancelearn: DecayAll skips a Long Distance Friend's whole turn, including LearnInfoAboutEachOther for the pairs it
        // owns (lower id). The hook runs EA's learn for exactly EA's condition.
        public static bool OwnsPair(ulong keyId, ulong otherId) { return keyId < otherId; }
        public static bool LearnPair(bool sameHousehold, bool bloodRelated) { return sameHousehold || bloodRelated; }
    }
}
