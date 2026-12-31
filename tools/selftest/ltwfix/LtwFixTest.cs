using System;
using Ts3Fixes;

// Offline checks of LtwFixCore (mods/ts3fixes/src/LtwFix.cs, docs/2031). The mutant rows are EA's own formulas: each
// one must give the broken answer the fix is there to change.
static class LtwFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's TryAddLifetimeWish else branch as a loop: how many calls before a pick is found (cap = endless)
    static int Calls(bool fixedOn, bool[] picksAreKeys, int cap)
    {
        int calls = 1;
        for (int i = 0; i < cap; i++)
        {
            bool pickIsKey = picksAreKeys[i % picksAreKeys.Length];
            if (fixedOn && LtwFixCore.RecurseStops(true, false, false, pickIsKey)) return calls;
            calls++;
            if (pickIsKey) return calls;
        }
        return cap;
    }

    // EA's ReachLevel5In4CareersMajorDreamCheckFunction count; fixedOn counts each career with LtwFixCore.ReachedLevel
    static int Careers(bool fixedOn, int curGuid, int curLevel, int curHighest, int[] guids, int[] levels, int[] highest)
    {
        int num = 0, names = -1;
        if (curGuid >= 0 && (fixedOn ? LtwFixCore.ReachedLevel(curLevel, curHighest) : curLevel) >= 5) { num++; names = curGuid; }
        for (int i = 0; i < guids.Length; i++)
            if (guids[i] != names && (fixedOn ? LtwFixCore.ReachedLevel(levels[i], highest[i]) : levels[i]) >= 5) num++;
        return num;
    }

    static int Main()
    {
        // household gate
        Check(LtwFixCore.Applies(true, false, false) && LtwFixCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!LtwFixCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(LtwFixCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!LtwFixCore.Applies(false, true, true) && !LtwFixCore.Applies(false, true, false), "hh switch alone does nothing");

        // 2. ltwcashcount
        Check(LtwFixCore.CashTarget(LtwFixCore.kCashLtw, 61000f, 50000) == 61000f, "cash LTW raised by the funds at pick: the node's target");
        Check(LtwFixCore.CashTarget(LtwFixCore.kCashLtw, 50000f, 50000) == 50000f, "cash LTW not raised: the same number");
        Check(LtwFixCore.CashTarget(LtwFixCore.kCashLtw, 0f, 50000) == 50000f, "no InternalCount: EA's number");
        Check(LtwFixCore.CashTarget(990318799u, 0f, 2000) == 2000f && LtwFixCore.CashTarget(990318799u, 7000f, 2000) == 2000f, "'Have more than $n simoleons' (same count function): EA's number");

        // 3. bsltwguard (EA: the step always runs)
        Check(LtwFixCore.BsSkip(true, false, false, false, false) && LtwFixCore.BsSkip(true, false, true, false, true), "no wish manager: skipped (EA throws after the dialog)");
        Check(!LtwFixCore.BsSkip(true, true, true, true, false), "household graduate without an LTW: EA's picker");
        Check(LtwFixCore.BsSkip(true, true, true, true, true), "household graduate with an LTW, hh on: kept, no picker");
        Check(!LtwFixCore.BsSkip(true, false, true, true, true), "household graduate with an LTW, hh off: EA's picker");
        Check(!LtwFixCore.BsSkip(false, true, false, false, true), "switch off: EA");

        // 4. ltwretest
        Check(LtwFixCore.RetestCandidate("DefaultCheckFunction", "CareerLevelGreaterThanOrEqualToN") && LtwFixCore.RetestCandidate(null, "CareerLevelGreaterThanOrEqualToN"), "Level 10 active career LTW (no check function): probed");
        Check(!LtwFixCore.RetestCandidate("Level10OfFortuneTellerMysticBranchMajorDreamCheckFunction", "CareerLevelGreaterThanOrEqualToN"), "a real check function: EA's own test at pick time");
        Check(!LtwFixCore.RetestCandidate("DefaultCheckFunction", "CountFeedbackFunction") && !LtwFixCore.RetestCandidate("DefaultCheckFunction", null), "other feedback (counts start at 0): left alone");
        Check(!LtwFixCore.RetestCandidate("SocialCheckFunction", "CareerLevelGreaterThanOrEqualToN"), "social check: left alone");

        // 5. ltwrecurse
        Check(Calls(false, new bool[] { false }, 1000) == 1000, "mutant (EA): an empty pick list calls itself without end");
        Check(Calls(true, new bool[] { false }, 1000) == 1, "fixed: one call, then stop");
        Check(Calls(true, new bool[] { true }, 1000) == 2 && Calls(false, new bool[] { true }, 1000) == 2, "a pick EA can find: one more call, as EA");
        Check(!LtwFixCore.RecurseStops(false, false, false, false), "switch off: EA");
        Check(!LtwFixCore.RecurseStops(true, true, false, false) && !LtwFixCore.RecurseStops(true, false, true, false), "completed, or a wish EA can find: EA's own branches");

        // 10. ltwcareerhighest
        Check(LtwFixCore.ReachedLevel(4, 6) == 6 && LtwFixCore.ReachedLevel(6, -1) == 6 && LtwFixCore.ReachedLevel(3, 3) == 3, "highest reached, never below the level held");
        int[] g = { 1, 2, 3 }, lv = { 5, 6, 2 }, hi = { 5, 6, 7 };
        Check(Careers(false, 4, 4, 8, g, lv, hi) == 2, "mutant (EA): demoted to 4 and left at 2 after level 7: 2 careers");
        Check(Careers(true, 4, 4, 8, g, lv, hi) == 4, "fixed: 4 careers reached level 5");
        Check(Careers(true, 4, 4, -1, g, lv, new int[] { -1, -1, -1 }) == Careers(false, 4, 4, -1, g, lv, new int[] { -1, -1, -1 }), "no highest recorded: EA's count");
        Check(Careers(true, 1, 7, 7, g, lv, hi) == 3, "the current career is not counted twice from the quit list");
        // the hook's shape: EA's check first, then LtwFixCore.ReachedCount / CareersPromote
        bool[] none = { false, false, false }, first = { true, false, false };
        Check(LtwFixCore.ReachedCount(true, 4, 8, none, lv, hi) == Careers(true, 4, 4, 8, g, lv, hi), "core count: the simulation's fixed count (4)");
        Check(LtwFixCore.ReachedCount(true, 7, 7, first, lv, hi) == 3, "core count: the current career's quit entry skipped");
        Check(LtwFixCore.ReachedCount(true, 4, 4, first, lv, hi) == 3, "core count: a current career under 5 does not hide its quit entry");
        Check(LtwFixCore.ReachedCount(false, -1, -1, none, lv, hi) == 3, "core count: no job, quit careers only");
        Check(LtwFixCore.ReachedCount(true, 4, -1, none, lv, new int[] { -1, -1, -1 }) == Careers(false, 4, 4, -1, g, lv, new int[] { -1, -1, -1 }), "core count: no highest recorded, EA's count");
        Check(LtwFixCore.CareersPromote(false, 4) && !LtwFixCore.CareersPromote(false, 3), "EA's not yet: complete at 4 reached, not at 3");
        Check(!LtwFixCore.CareersPromote(true, 0), "EA's complete is returned as it is");
        bool never = true;
        for (int c = 0; c < 8; c++) if (c >= 4 && !LtwFixCore.CareersPromote(false, c)) never = false;
        Check(never, "every count of 4 or more completes");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
