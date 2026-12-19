using System;
using Ts3Fixes;

// Offline self-check of StudentLeaveCore (docs/2143).
static class StudentLeaveTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(!StudentLeaveCore.Active(false, false, false), "both off, NPC: EA");
        Check(!StudentLeaveCore.Active(false, false, true), "both off, household: EA");
        Check(StudentLeaveCore.Active(true, false, false), "npc switch, NPC: fixed");
        Check(!StudentLeaveCore.Active(true, false, true), "npc switch, household: EA");
        Check(StudentLeaveCore.Active(false, true, true), "hh switch, household: fixed");
        Check(!StudentLeaveCore.Active(false, true, false), "hh switch only, NPC: EA");
        Check(StudentLeaveCore.Active(true, true, true) && StudentLeaveCore.Active(true, true, false), "both on: everyone");
        Check(StudentLeaveCore.NeedsList(true, true, true), "lone student of the degree, null list: given");
        Check(!StudentLeaveCore.NeedsList(true, true, false), "list already there: untouched");
        Check(!StudentLeaveCore.NeedsList(true, false, true), "other degree: EA's loop skips it, untouched");
        Check(!StudentLeaveCore.NeedsList(false, true, true), "not an academic: untouched");
        Console.WriteLine(sFails == 0 ? "studentleave selftest: ok" : "studentleave selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
