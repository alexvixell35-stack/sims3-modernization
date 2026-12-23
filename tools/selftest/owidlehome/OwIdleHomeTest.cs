using System;
using Ts3Fixes;

// Offline self-check of OwIdleHomeCore (docs/903).
static class OwIdleHomeTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    const int Reset = OwIdleHomeCore.kReset, Exempt = OwIdleHomeCore.kExempt, Skip = OwIdleHomeCore.kSkip;

    // defaults = the logged case (s1302): an NPC standing idle on its own home lot, queue empty, safe spot
    static int D(bool stationary = true, bool atHome = true, bool idle = true, bool standing = true, bool safe = true, bool inWorld = true, bool exempt = false)
    {
        return OwIdleHomeCore.Decide(stationary, atHome, idle, standing, safe, inWorld, exempt);
    }

    static void Main()
    {
        Check(D() == Skip, "idle NPC at home, Stationary: reset skipped");
        Check(D(stationary: false) == Reset, "Unroutable or other suffix: Overwatch resets");
        Check(D(atHome: false) == Reset, "away from home (street, other lot): Overwatch resets");
        Check(D(idle: false) == Reset, "an interaction or a queued one: Overwatch resets");
        Check(D(standing: false) == Reset, "in a bed, chair, car or other posture: Overwatch resets");
        Check(D(safe: false) == Reset, "spot not safely routable or hidden room: Overwatch resets");
        Check(D(inWorld: false) == Reset, "not in the world: Overwatch resets");
        Check(D(exempt: true) == Exempt, "household / selected / unknown scope: left to Overwatch");
        // any single failed condition keeps Overwatch's reset, also for exempt Sims
        for (int m = 1; m < 64; m++)
        {
            int r = D((m & 1) == 0, (m & 2) == 0, (m & 4) == 0, (m & 8) == 0, (m & 16) == 0, (m & 32) == 0, false);
            Check(r == Reset, "mask " + m + ": reset");
            Check(D((m & 1) == 0, (m & 2) == 0, (m & 4) == 0, (m & 8) == 0, (m & 16) == 0, (m & 32) == 0, true) == Reset, "exempt mask " + m + ": reset");
        }
        Console.WriteLine(sFails == 0 ? "owidlehome self-check: ok" : "owidlehome self-check: " + sFails + " failures");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
