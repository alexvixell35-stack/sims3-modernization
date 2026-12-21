using System;
using Ts3Fixes;

// Offline self-check of DjBooHomeCore (docs/2582).
static class DjBooHomeTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(DjBooHomeCore.LeaveFired(true, true, false, false), "second boo in the window, roll won: leave");
        Check(!DjBooHomeCore.LeaveFired(true, true, false, true), "second boo in the window, roll lost: stays");
        Check(!DjBooHomeCore.LeaveFired(true, true, true, false), "wait expired (EA removed the entry): no leave");
        Check(!DjBooHomeCore.LeaveFired(false, false, false, true), "first boo: no leave");
        Check(!DjBooHomeCore.LeaveFired(true, false, false, false), "no EA answer seen: no leave");
        Check(DjBooHomeCore.Decide(false, true, true, false, false, false) == DjBooHomeCore.kEa, "off: EA");
        Check(DjBooHomeCore.Decide(true, true, true, false, false, false) == DjBooHomeCore.kVirtualHome, "homeless NPC leaves: virtual home");
        Check(DjBooHomeCore.Decide(true, false, true, false, false, false) == DjBooHomeCore.kEa, "homeless NPC stays: EA");
        Check(DjBooHomeCore.Decide(true, true, true, true, false, false) == DjBooHomeCore.kEa, "player's Sim without a home lot: EA (nothing pushed)");
        Check(DjBooHomeCore.Decide(true, true, false, false, true, false) == DjBooHomeCore.kEa, "NPC with a home: EA's go-home");
        Check(DjBooHomeCore.Decide(true, true, false, true, true, false) == DjBooHomeCore.kCancellable, "player's Sim: cancellable");
        Check(DjBooHomeCore.Decide(true, true, false, true, true, true) == DjBooHomeCore.kEa, "already cancellable: EA");
        Check(DjBooHomeCore.Decide(true, true, false, true, false, false) == DjBooHomeCore.kEa, "no go-home found: EA");
        Console.WriteLine(sFails == 0 ? "djboohome selftest: ok" : "djboohome selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
