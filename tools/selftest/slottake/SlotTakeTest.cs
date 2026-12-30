using System;
using System.Collections.Generic;
using Ts3Agent;

// Offline checks of SlotTakeCore (slot_take run-time pick, mods/ts3agent/src/plugin/SlotTakeCore.cs).
static class SlotTakeTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        List<ulong> o = SlotTakeCore.Order(new ulong[] { 30, 10, 20, 10 }, new List<ulong> { 20 }, new ulong[] { 99, 10 });
        Check(o.Count == 3 && o[0] == 10 && o[1] == 30 && o[2] == 99, "run-time lots sorted, excluded dropped, fallback last, no duplicates");
        Check(SlotTakeCore.Order(null, null, new ulong[] { 5 }).Count == 1, "only the fallback when no lot is vacant");
        Check(SlotTakeCore.Order(new ulong[] { 7 }, new List<ulong> { 7 }, new ulong[] { 7 }).Count == 0, "an excluded lot is dropped from the fallback too");
        Check(SlotTakeCore.SameMax(new ulong[] { 1, 2, 1 }) == 2 && SlotTakeCore.SameMax(new ulong[0]) == 0 && SlotTakeCore.SameMax(new ulong[] { 1, 2 }) == 1, "same-venue count");
        Check(SlotTakeCore.Fail(0, 0, 0, 0, 2, false).StartsWith("no lot qualifies"), "no candidate");
        Check(SlotTakeCore.Fail(4, 4, 0, 0, 2, false).StartsWith("every candidate"), "all tried, none held");
        Check(SlotTakeCore.Fail(4, 1, 1, 1, 2, false) == "", "still running");
        Check(SlotTakeCore.Fail(4, 2, 1, 1, 2, true).StartsWith("held 1"), "count too low at the deadline");
        Check(SlotTakeCore.Fail(4, 2, 2, 2, 2, true) == "", "enough: no failure");
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
