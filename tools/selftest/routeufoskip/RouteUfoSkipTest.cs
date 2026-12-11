using System;
using Ts3Fixes;

// Offline self-check of RouteUfoSkipCore (docs/894).
static class RouteUfoSkipTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const int EA = RouteUfoSkipCore.kEa, SKIP = RouteUfoSkipCore.kSkip, HH = RouteUfoSkipCore.kHhExempt;
        // in, home, pending, bikes, ignoreDrive, ufo, mayExist, hh
        Check(RouteUfoSkipCore.Decide(true, true, false, false, false, true, false, false) == SKIP, "SetRouteOptions shape, no UFO: skip");
        Check(RouteUfoSkipCore.Decide(true, true, false, false, false, true, false, true) == HH, "household: exempt");
        Check(RouteUfoSkipCore.Decide(true, true, false, false, false, true, true, false) == EA, "a UFO may exist: EA");
        Check(RouteUfoSkipCore.Decide(false, true, false, false, false, true, false, false) == EA, "outside SetRouteOptions: EA");
        Check(RouteUfoSkipCore.Decide(true, false, false, false, false, true, false, false) == EA, "not the home lot (follower leader call): EA");
        Check(RouteUfoSkipCore.Decide(true, true, true, false, false, true, false, false) == EA, "add pending: EA");
        Check(RouteUfoSkipCore.Decide(true, true, false, true, false, true, false, false) == EA, "bikes allowed: EA");
        Check(RouteUfoSkipCore.Decide(true, true, false, false, true, true, false, false) == EA, "ignore can-drive: EA");
        Check(RouteUfoSkipCore.Decide(true, true, false, false, false, false, false, false) == EA, "UFO not allowed: EA");

        RouteUfoSkipCore.Presence p = new RouteUfoSkipCore.Presence();
        const long life = 100;
        Check(p.NeedCount(0, life) && p.MayExist(0), "unknown: count needed, may exist");
        p.Counted(0, 10, 0);
        Check(!p.NeedCount(50, life) && !p.MayExist(0), "counted none: trusted");
        Check(p.MayExist(1), "a UFO started since the count: may exist");
        Check(p.NeedCount(110, life), "expired: count again");
        Check(p.NeedCount(5, life), "clock went back: count again");
        p.Counted(2, 200, 1);
        Check(p.MayExist(1) && !p.NeedCount(250, life), "counted two: may exist");
        p.Counted(-1, 300, 1);
        Check(!p.MayExist(1), "negative count read as none");
        p.Forget();
        Check(p.NeedCount(300, life) && p.MayExist(1), "forgotten: unknown");
        Console.WriteLine(sFails == 0 ? "routeufoskip selftest: ok" : "routeufoskip selftest: " + sFails + " FAIL");
        if (sFails != 0) Environment.Exit(1);
    }
}
