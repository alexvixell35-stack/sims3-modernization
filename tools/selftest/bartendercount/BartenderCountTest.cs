using System;
using Ts3Fixes;

// Offline self-check of BartenderCountCore (docs/2581).
static class BartenderCountTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static bool Fixed(bool requested, bool anyAssigned, int extra, int asked, bool firstSet)
    {
        bool ea = BartenderCountCore.EaNeeds(requested, anyAssigned, extra, asked);
        return ea && !BartenderCountCore.Refuse(ea, requested, firstSet);
    }

    static void Main()
    {
        // a new hire: requested, nobody assigned -> EA assigns, the fix too
        Check(Fixed(true, false, 0, 0, false), "new hire assigned");
        Check(Fixed(true, false, 1, 3, false), "new hire assigned with stale counts");
        // a live multi-bar hire: first bartender on the job, extras still owed -> assigned
        Check(Fixed(false, true, 1, 3, true), "owed extra assigned while the first works");
        Check(!Fixed(false, true, 3, 3, true), "all extras there");
        // stale counts, no first bartender (hire cut short, then a one-bar hire): EA keeps assigning, the fix stops
        Check(BartenderCountCore.EaNeeds(false, true, 1, 3), "EA would assign another");
        Check(!Fixed(false, true, 1, 3, false), "fixed: no extra without a first bartender");
        // the stale count never moves under EA: every call is another bartender
        int spawned = 0; for (int i = 0; i < 10; i++) if (BartenderCountCore.EaNeeds(false, true, 1, 3)) spawned++;
        Check(spawned == 10, "EA spawns every call");
        Check(!BartenderCountCore.Refuse(false, false, false), "EA no stays no");
        Console.WriteLine(sFails == 0 ? "bartendercount selftest: ok" : "bartendercount selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
