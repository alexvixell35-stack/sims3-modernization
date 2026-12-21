using System;
using Ts3Fixes;

// Offline self-check of HolidaySeasonLenCore (docs/2586).
static class HolidaySeasonLenTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // on, in world, season enabled
        Check(HolidaySeasonLenCore.Decide(true, true, true, true, true, false, true, false) == HolidaySeasonLenCore.kEa, "pending holiday: EA moves it");
        Check(HolidaySeasonLenCore.Decide(true, true, true, true, true, true, true, false) == HolidaySeasonLenCore.kKeepRunning, "holiday running: kept");
        Check(HolidaySeasonLenCore.Decide(true, true, true, false, false, false, true, false) == HolidaySeasonLenCore.kSkipDone, "holiday done: no second one");
        Check(HolidaySeasonLenCore.Decide(true, true, true, false, false, false, true, true) == HolidaySeasonLenCore.kEa, "moved past without running: EA may schedule it");
        Check(HolidaySeasonLenCore.Decide(true, true, true, false, false, false, false, false) == HolidaySeasonLenCore.kEa, "no holiday this season yet: EA");
        Check(HolidaySeasonLenCore.Decide(false, true, true, false, false, false, true, false) == HolidaySeasonLenCore.kEa, "off: EA");
        Check(HolidaySeasonLenCore.Decide(true, false, true, true, true, true, true, false) == HolidaySeasonLenCore.kEa, "not in world: EA");
        Check(HolidaySeasonLenCore.Decide(true, true, false, true, true, true, true, false) == HolidaySeasonLenCore.kEa, "season disabled: EA clears");
        Check(HolidaySeasonLenCore.MovedPast(true, false), "pending moved into the past");
        Check(!HolidaySeasonLenCore.MovedPast(true, true), "pending moved, still ahead");
        Check(!HolidaySeasonLenCore.MovedPast(false, false), "nothing pending");
        Console.WriteLine(sFails == 0 ? "holidayseasonlen selftest: ok" : "holidayseasonlen selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
