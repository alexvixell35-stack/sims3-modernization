using System;
using Ts3Fixes;

// Offline self-check of HouseboatNoDestCore (HouseboatNoDest.cs, docs/2006): spot, goal set, due rule, cooldown.
static class HouseboatNoDestTest
{
    delegate bool DueFn(int plans, int goals, bool cooling);
    delegate bool CoolFn(long now, long last, long cd);

    static int DueChecks(DueFn d, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL " + w); } };
        ck(d(3, 2, false), "3 plans, 2 goals: due");
        ck(!d(2, 2, false), "2 plans: not yet");
        ck(!d(5, 1, false), "one goal only: a goal-specific failure, not the Sim's state");
        ck(!d(3, 2, true), "cooling: no dump");
        ck(d(9, 4, false), "more is due too");
        return f;
    }

    static int CoolChecks(CoolFn c, bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL " + w); } };
        ck(!c(100, 0, 50), "never dumped: not cooling");
        ck(c(120, 100, 50), "inside the cooldown");
        ck(!c(150, 100, 50), "cooldown over");
        ck(!c(90, 100, 50), "clock went back (new load): not cooling");
        return f;
    }

    static int GoalChecks(bool loud)
    {
        int f = 0;
        Action<bool, string> ck = (ok, w) => { if (!ok) { f++; if (loud) Console.WriteLine("FAIL " + w); } };
        ulong[] ids = new ulong[HouseboatNoDestCore.kMaxTargets];
        ck(HouseboatNoDestCore.AddTarget(ids, 7) == 1, "first goal");
        ck(HouseboatNoDestCore.AddTarget(ids, 7) == 1, "same goal again");
        ck(HouseboatNoDestCore.AddTarget(ids, 0) == 1, "id 0 is not a goal");
        ck(HouseboatNoDestCore.AddTarget(ids, 9) == 2, "second goal");
        for (ulong i = 10; i < 20; i++) HouseboatNoDestCore.AddTarget(ids, i);
        ck(HouseboatNoDestCore.AddTarget(ids, 99) == HouseboatNoDestCore.kMaxTargets, "full table stays at its size");
        ck(HouseboatNoDestCore.SameSpot(0.9f, 0.4f) && !HouseboatNoDestCore.SameSpot(1.1f, 0f) && !HouseboatNoDestCore.SameSpot(0f, -0.6f), "spot tolerance");
        ck(HouseboatNoDestCore.kSlot == 119204 && HouseboatNoDestCore.kSlots == 8, "slots 119204-119211 (reservation fixes-119204)");
        return f;
    }

    static void Main()
    {
        int fails = DueChecks(HouseboatNoDestCore.Due, true) + CoolChecks(HouseboatNoDestCore.Cooling, true) + GoalChecks(true);
        DueFn[] md = {
            (p, g, c) => p >= HouseboatNoDestCore.kMinPlans && g >= HouseboatNoDestCore.kMinTargets,   // cooldown ignored
            (p, g, c) => !c && p >= HouseboatNoDestCore.kMinPlans,                                       // goal count ignored
            (p, g, c) => !c && p > HouseboatNoDestCore.kMinPlans && g >= HouseboatNoDestCore.kMinTargets, // off by one
            (p, g, c) => false,                                                                          // never
        };
        CoolFn[] mc = {
            (n, l, cd) => n - l < cd,                     // never-dumped Sims cool
            (n, l, cd) => l != 0 && n - l <= cd,          // edge included
            (n, l, cd) => l != 0 && n - l < cd,           // a clock going back cools forever
        };
        int caught = 0;
        for (int i = 0; i < md.Length; i++) if (DueChecks(md[i], false) > 0) caught++; else Console.WriteLine("FAIL due mutant " + i + " not caught");
        for (int i = 0; i < mc.Length; i++) if (CoolChecks(mc[i], false) > 0) caught++; else Console.WriteLine("FAIL cooldown mutant " + i + " not caught");
        int total = md.Length + mc.Length;
        Console.WriteLine("houseboatnodest: " + caught + " of " + total + " hand mutants caught");
        if (fails > 0 || caught != total) { Console.WriteLine("houseboatnodest selftest: FAIL"); Environment.Exit(1); }
        Console.WriteLine("houseboatnodest selftest: PASS");
    }
}
