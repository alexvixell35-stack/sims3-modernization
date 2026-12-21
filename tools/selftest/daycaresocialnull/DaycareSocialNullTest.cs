using System;
using Ts3Fixes;

// Offline self-check of DaycareSocialNullCore (docs/2492).
static class DaycareSocialNullTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(DaycareSocialNullCore.EaThrows(false, false), "no description: EA throws");
        Check(DaycareSocialNullCore.EaThrows(true, false), "description, no Sim: EA throws");
        Check(!DaycareSocialNullCore.EaThrows(true, true), "child present: EA is fine");
        Check(DaycareSocialNullCore.Decide(false, true) == DaycareSocialNullCore.kEa, "off: EA");
        Check(DaycareSocialNullCore.Decide(true, false) == DaycareSocialNullCore.kEa, "on, all children present: EA");
        Check(DaycareSocialNullCore.Decide(true, true) == DaycareSocialNullCore.kOwn, "on, a missing child: guarded check");
        Console.WriteLine(sFails == 0 ? "daycaresocialnull selftest: ok" : "daycaresocialnull selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
