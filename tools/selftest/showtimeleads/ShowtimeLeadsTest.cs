using System;
using Ts3Fixes;

// Offline checks of ShowtimeLeadsCore (mods/ts3fixes/src/ShowtimeLeadsCore.cs, docs/2365).
static class ShowtimeLeadsTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(ShowtimeLeadsCore.LightFlagStale(true, true, 0), "flag set, no sequence running: stale");
        Check(!ShowtimeLeadsCore.LightFlagStale(true, true, 1), "flag set by a running sequence: wait as EA");
        Check(!ShowtimeLeadsCore.LightFlagStale(true, false, 0), "flag clear: nothing to do");
        Check(!ShowtimeLeadsCore.LightFlagStale(false, true, 0), "off: EA");
        Check(!ShowtimeLeadsCore.LightWaitOver(true, ShowtimeLeadsCore.kLightWaitCap), "wait up to the cap");
        Check(ShowtimeLeadsCore.LightWaitOver(true, ShowtimeLeadsCore.kLightWaitCap + 1), "wait past the cap ends");
        Check(!ShowtimeLeadsCore.LightWaitOver(false, 100000), "off: EA waits");
        Check(ShowtimeLeadsCore.LightClearAfter(true, false, true), "interrupted sequence: flag cleared");
        Check(!ShowtimeLeadsCore.LightClearAfter(true, true, true), "returned sequence: EA's flag kept");
        Check(!ShowtimeLeadsCore.LightClearAfter(false, false, true), "off: never cleared");
        Check(ShowtimeLeadsCore.VolunteerStep(true, false, false, 0) == 1, "volunteer gone ends the wait");
        Check(ShowtimeLeadsCore.VolunteerStep(false, true, true, 9999) == 0, "empty queue goes on to EA's run");
        Check(ShowtimeLeadsCore.VolunteerStep(false, false, true, 0) == 2, "magician cancelled ends the wait");
        Check(ShowtimeLeadsCore.VolunteerStep(false, false, false, ShowtimeLeadsCore.kVolunteerWaitCap) == 3, "cap ends the wait");
        Check(ShowtimeLeadsCore.VolunteerStep(false, false, false, ShowtimeLeadsCore.kVolunteerWaitCap - 1) == 4, "under the cap: wait");
        Check(ShowtimeLeadsCore.FootprintAfterRoute(true, false, true, false, false) == 1, "setup route failed: restore");
        Check(ShowtimeLeadsCore.FootprintAfterRoute(false, false, true, false, false) == 2, "off: would restore");
        Check(ShowtimeLeadsCore.FootprintAfterRoute(true, true, true, false, false) == 0, "routed: EA");
        Check(ShowtimeLeadsCore.FootprintAfterRoute(true, false, false, false, false) == 0, "other caller: EA");
        Check(ShowtimeLeadsCore.FootprintAfterRoute(true, false, true, true, false) == 0, "show in progress: EA");
        Check(ShowtimeLeadsCore.FootprintAfterRoute(true, false, true, false, true) == 0, "SimFest: EA");
        Console.WriteLine("showtimeleads: " + (sRun - sFail) + "/" + sRun + " checks pass");
        return sFail == 0 ? 0 : 1;
    }
}
