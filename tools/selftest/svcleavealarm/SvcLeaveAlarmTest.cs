using System;
using Ts3Fixes;

// Offline self-check of SvcLeaveAlarmCore (docs/12100).
static class SvcLeaveAlarmTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(SvcLeaveAlarmCore.Decide(true, "LeaveLot`1", false) == SvcLeaveAlarmCore.kSkip, "leaving, on: skipped");
        Check(SvcLeaveAlarmCore.Decide(true, "NPCIsFired", false) == SvcLeaveAlarmCore.kSkip, "fired, on: skipped");
        Check(SvcLeaveAlarmCore.Decide(true, "Cleaning", false) == SvcLeaveAlarmCore.kEa, "maid at work: EA");
        Check(SvcLeaveAlarmCore.Decide(true, "BeInappropriate", false) == SvcLeaveAlarmCore.kEa, "inappropriate maid: EA");
        Check(SvcLeaveAlarmCore.Decide(true, "HangAroundBeforeLeaving", false) == SvcLeaveAlarmCore.kEa, "hang-around: EA");
        Check(SvcLeaveAlarmCore.Decide(true, "ParentsHaveLeft", false) == SvcLeaveAlarmCore.kEa, "babysitting: EA");
        Check(SvcLeaveAlarmCore.Decide(true, "", true) == SvcLeaveAlarmCore.kDrop, "exited, on: alarm removed");
        Check(SvcLeaveAlarmCore.Decide(true, "LeaveLot`1", true) == SvcLeaveAlarmCore.kDrop, "exited while leaving: removed");
        Check(SvcLeaveAlarmCore.Decide(false, "LeaveLot`1", false) == SvcLeaveAlarmCore.kEa, "off: EA");
        Check(SvcLeaveAlarmCore.Decide(false, "", true) == SvcLeaveAlarmCore.kEa, "off, exited: EA");
        Check(!SvcLeaveAlarmCore.Leaving("LeaveLot"), "plain name is not the generic state");
        Console.WriteLine(sFails == 0 ? "svcleavealarm selftest: ok" : "svcleavealarm selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
