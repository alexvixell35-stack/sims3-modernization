using System;
using Ts3Fixes;

// Offline checks of PanicDrownTimerCore (mods/ts3fixes/src/PanicDrownTimerCore.cs, docs/2747). The rows use a timeout of 30;
// the shipped kDrownTimeout is 90, and the rule takes it as an argument.
static class PanicDrownTimerTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(PanicDrownTimerCore.Effective(31f, 0f) == 31f, "no reset: the loop's own lifetime");
        Check(PanicDrownTimerCore.Effective(45f, 31f) == 14f, "counted from the reset");
        Check(PanicDrownTimerCore.Effective(5f, 31f) == 0f, "never negative");
        // EA's reset point
        Check(PanicDrownTimerCore.ResetsNow(30f, 0f, 30f, true), "at the timeout, rescuing: reset");
        Check(!PanicDrownTimerCore.ResetsNow(29.9f, 0f, 30f, true), "before the timeout: no reset");
        Check(!PanicDrownTimerCore.ResetsNow(31f, 0f, 30f, false), "not rescuing: no reset");
        Check(!PanicDrownTimerCore.ResetsNow(45f, 31f, 30f, true), "inside the restarted timeout: no second reset yet");
        Check(PanicDrownTimerCore.ResetsNow(61f, 31f, 30f, true), "restarted timeout out, still rescuing: reset again");
        // where EA as shipped gives up too early
        Check(PanicDrownTimerCore.GivesUpEarly(32f, 31f, 30f, false), "one pass after the reset, Rescue gone: EA ends, 29 s early");
        Check(PanicDrownTimerCore.GivesUpEarly(60.9f, 31f, 30f, false), "just inside the restarted timeout");
        Check(!PanicDrownTimerCore.GivesUpEarly(61f, 31f, 30f, false), "restarted timeout out: ending is right");
        Check(!PanicDrownTimerCore.GivesUpEarly(32f, 0f, 30f, false), "never reset: ending is EA's plain timeout");
        Check(!PanicDrownTimerCore.GivesUpEarly(32f, 31f, 30f, true), "still rescuing: EA waits anyway");
        Check(!PanicDrownTimerCore.GivesUpEarly(20f, 0f, 30f, false), "before the timeout: nothing ends");
        Check(!PanicDrownTimerCore.GivesUpEarly(20f, 31f, 30f, false), "a lifetime below the timeout never ends the wait, whatever the reset");
        Console.WriteLine("panicdrowntimer selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
