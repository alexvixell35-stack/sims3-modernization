using System;
using Ts3Fixes;

// Offline checks of XpSkillCapCore (xpskillcap, docs/2125), on EA's ActiveCareers numbers (cap 0.3, 0.25 per skill at 10).
static class XpSkillCapTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return Math.Abs(a - b) < 1e-4f; }

    static int Main()
    {
        // firefighter, Athletic 10 + Handiness 10: sum 1.5, past 1.3; EA gives 0.3, meant 1.3
        Check(XpSkillCapCore.CapBranch(1.5f, 0.3f), "1.5 hits the cap branch");
        Check(Near(XpSkillCapCore.Meant(1.5f, 0.3f), 1.3f), "meant 1.3");
        Check(XpSkillCapCore.Decide(1.5f, 0.3f, true, false, false) == XpSkillCapCore.kFix, "NPC fixed with xpskillcap");
        Check(XpSkillCapCore.Decide(1.5f, 0.3f, false, true, false) == XpSkillCapCore.kExempt, "NPC left with only hh on");
        Check(XpSkillCapCore.Decide(1.5f, 0.3f, true, false, true) == XpSkillCapCore.kExempt, "household left with hh off");
        Check(XpSkillCapCore.Decide(1.5f, 0.3f, false, true, true) == XpSkillCapCore.kFix, "household fixed with hh on");
        // single-skill career at 10: 1.25, below the cap: the game's body
        Check(!XpSkillCapCore.CapBranch(1.25f, 0.3f), "1.25 below the cap");
        Check(XpSkillCapCore.Decide(1.25f, 0.3f, true, true, true) == XpSkillCapCore.kGame, "1.25 runs the game");
        Check(Near(XpSkillCapCore.Meant(1.25f, 0.3f), 1.25f), "below the cap the sum stays");
        // exactly at the cap: EA's test is strict, the game's body runs
        Check(XpSkillCapCore.Decide(1.3f, 0.3f, true, true, true) == XpSkillCapCore.kGame, "1.3 equal: game");
        // a larger cap (Singer row 2): the meant value is never below 1 when the branch fires
        Check(Near(XpSkillCapCore.Meant(3.5f, 2f), 3f), "cap 2: meant 3");
        Console.WriteLine("xpskillcap selftest: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
