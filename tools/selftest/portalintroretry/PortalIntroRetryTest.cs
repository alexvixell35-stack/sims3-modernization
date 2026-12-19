using System;
using Ts3Fixes;

// Offline checks of PortalIntroRetryCore (mods/ts3fixes/src/PortalIntroRetryCore.cs, docs/2141).
static class PortalIntroRetryTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        Check(PortalIntroRetryCore.Retry(true, false, true, false), "no active home lot: EA would return with no retry; the fix arms one");
        Check(!PortalIntroRetryCore.Retry(false, false, true, false), "switch off: EA runs");
        Check(!PortalIntroRetryCore.Retry(true, false, true, true), "home lot present: EA spawns the portal");
        Check(!PortalIntroRetryCore.Retry(true, true, true, false), "portal already there: EA marks the intro done");
        Check(!PortalIntroRetryCore.Retry(true, false, false, false), "intro may not run yet: EA re-arms itself");
        Console.WriteLine("portalintroretry: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
