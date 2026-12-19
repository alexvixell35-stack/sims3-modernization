namespace Ts3Fixes
{
    // Game-independent rules of xpskillcap (XpSkillCap.cs, docs/2125). Offline selftest: tools/selftest/xpskillcap.
    public static class XpSkillCapCore
    {
        public const int kGame = 0, kFix = 1, kExempt = 2;

        // XpBasedCareer.ApplyXpBasedCareerModifiers sums 1 + each skill's XP_Gain_Multiplier_Contribution and then, when
        // the sum is above 1 + cap, sets it to the cap itself (0.3 in EA's ActiveCareers data), not to 1 + cap. True when
        // that branch fires, so the game's multiplier would be `cap` where EA meant 1 + cap.
        public static bool CapBranch(float sum, float cap)
        {
            return sum > 1f + cap;
        }

        // The multiplier EA meant: the sum, capped at 1 + cap.
        public static float Meant(float sum, float cap)
        {
            return sum > 1f + cap ? 1f + cap : sum;
        }

        // on: xpskillcap (Sims outside the player's household); hh: xpskillcaphh (the player's household).
        public static int Decide(float sum, float cap, bool on, bool hh, bool household)
        {
            if (!CapBranch(sum, cap)) return kGame;
            if (household ? !hh : !on) return kExempt;
            return kFix;
        }
    }
}
