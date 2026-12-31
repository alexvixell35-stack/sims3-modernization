namespace Ts3Fixes
{
    // Game-independent rules of the lifetime-wish fixes (LtwFix.cs, docs/2031). Self-check: tools/selftest/ltwfix.
    public static class LtwFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 2. ltwcashcount ----
        // "*$n simoleons in cash": the ActiveDreamNode constructor raises this LTW's InternalCount by the cash the Sim has
        // when it is picked, and the check and feedback functions test InternalCount.
        public const uint kCashLtw = 3609988628u;

        // The target the progress text shows: InternalCount for the cash LTW, EA's InputNumber for anything else (the
        // "Have more than $n simoleons" wish shares the count function and has no InternalCount of its own).
        public static float CashTarget(uint primitiveId, float internalCount, int inputNumber)
        {
            return primitiveId == kCashLtw && internalCount > 0f ? internalCount : inputNumber;
        }

        // ---- 3. bsltwguard ----
        // Whether BoardingSchool.RemoveCommon leaves out its lifetime wish step (the no-cancel picker, then
        // TryAddLifetimeWish) for a young adult graduate: always when the Sim has no wish manager (EA throws after the
        // dialog); when the Sim had a lifetime wish before it graduated (AgingState's own young adult step asks only
        // when there is none), under the household rule.
        public static bool BsSkip(bool on, bool hhOn, bool player, bool hasManager, bool hadLtw)
        {
            if (!on) return false;
            if (!hasManager) return true;
            return hadLtw && Applies(on, hhOn, player);
        }

        // ---- 4. ltwretest ----
        // The LTW primitives the slot-0 retest probes: no check function of their own (DefaultCheckFunction, or none) and
        // EA's career level feedback, which only listens for a level-up. A Sim already at the level never gets one.
        public static bool RetestCandidate(string checkFunction, string feedbackFunction)
        {
            return (checkFunction == null || checkFunction == "DefaultCheckFunction") && feedbackFunction == "CareerLevelGreaterThanOrEqualToN";
        }

        // ---- 5. ltwrecurse ----
        // TryAddLifetimeWish, for a wish that is no key of sMajorWishes and not completed, assigns ChooseRandomLifetimeWish()
        // and calls itself. A pick that is no key either (0 for an empty pick list) takes the same branch again, without end.
        public static bool RecurseStops(bool on, bool completed, bool currentIsKey, bool pickIsKey)
        {
            return on && !completed && !currentIsKey && !pickIsKey;
        }

        // ---- 10. ltwcareerhighest ----
        // The level a career counts with for "Reach level 5 in 4 careers": the highest the Sim reached in it
        // (Occupation.HighestLevelAchieved, -1 when never set), never less than the level held now.
        public static int ReachedLevel(int careerLevel, int highestAchieved)
        {
            return highestAchieved > careerLevel ? highestAchieved : careerLevel;
        }

        // Careers that reached level 5: the current one, then each quit one (a quit entry for the current career is
        // skipped when the current one counted). Levels are ReachedLevel's.
        public static int ReachedCount(bool hasCurrent, int curLevel, int curHighest, bool[] quitIsCurrent, int[] quitLevels, int[] quitHighest)
        {
            int num = 0;
            bool curCounted = hasCurrent && ReachedLevel(curLevel, curHighest) >= 5;
            if (curCounted) num++;
            for (int i = 0; i < quitLevels.Length; i++)
                if (!(curCounted && quitIsCurrent[i]) && ReachedLevel(quitLevels[i], quitHighest[i]) >= 5) num++;
            return num;
        }

        // The hook turns EA's "not yet" into complete when 4 careers reached level 5; EA's complete is never undone.
        public static bool CareersPromote(bool eaComplete, int reachedCount) { return !eaComplete && reachedCount >= 4; }
    }
}
// mutant: ["the current career counted again from the quit list", "if (!(curCounted && quitIsCurrent[i]) && ReachedLevel(quitLevels[i], quitHighest[i]) >= 5) num++;", "if (ReachedLevel(quitLevels[i], quitHighest[i]) >= 5) num++;"]
// mutant: ["the level held now (EA)", "bool curCounted = hasCurrent && ReachedLevel(curLevel, curHighest) >= 5;", "bool curCounted = hasCurrent && curLevel >= 5;"]
// mutant: ["quit careers at the level held (EA)", "if (!(curCounted && quitIsCurrent[i]) && ReachedLevel(quitLevels[i], quitHighest[i]) >= 5) num++;", "if (!(curCounted && quitIsCurrent[i]) && quitLevels[i] >= 5) num++;"]
// mutant: ["3 careers complete", "return !eaComplete && reachedCount >= 4;", "return !eaComplete && reachedCount >= 3;"]
// mutant: ["highest only, the level held ignored", "return highestAchieved > careerLevel ? highestAchieved : careerLevel;", "return highestAchieved;"]
