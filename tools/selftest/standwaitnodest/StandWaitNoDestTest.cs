using System;
using Ts3Fixes;

// Offline checks of StandWaitNoDestCore (standwaitnodest, docs/955 §2).
static class StandWaitNoDestTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // bug case (MopPuddle / GoHome / GetInPool waits of 20-22 sim-min with 2-4 failed passes): two no-destination passes end it
        int run = StandWaitNoDestCore.Run(StandWaitNoDestCore.Run(0, false, true), false, true);
        Check(run == 2 && StandWaitNoDestCore.Decide(run, 2, true, true, false) == StandWaitSocialCore.kGiveUp, "2 passes with no destination: the wait ends");
        Check(StandWaitNoDestCore.Decide(1, 2, true, true, false) == StandWaitSocialCore.kKeep, "one pass: wait on");
        Check(StandWaitNoDestCore.Run(1, false, false) == 0, "a pass that failed for another reason (no path, lock): count starts again");
        Check(StandWaitNoDestCore.Run(5, true, true) == 0 && StandWaitNoDestCore.Decide(0, 2, true, true, false) == StandWaitSocialCore.kKeep, "social: standwaitsocial's rule, not this one");
        Check(StandWaitNoDestCore.Decide(2, 2, false, true, false) == StandWaitSocialCore.kWould, "off: would");
        Check(StandWaitNoDestCore.Decide(2, 2, true, false, false) == StandWaitSocialCore.kExempt, "household without standwaitnodesthh: exempt");
        Check(StandWaitNoDestCore.Decide(2, 2, true, true, true) == StandWaitSocialCore.kYieldFirst, "a push or cancel this cycle goes first");
        Check(StandWaitNoDestCore.Decide(10, 0, true, true, false) == StandWaitSocialCore.kGiveUp && StandWaitNoDestCore.Decide(9, 99, true, true, false) == StandWaitSocialCore.kKeep, "tuning clamped (1-10)");
        Check(StandWaitNoDestCore.Run(1000, false, true) == 1000, "count capped");
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
