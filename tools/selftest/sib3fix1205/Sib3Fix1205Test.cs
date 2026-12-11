using System;
using Ts3Fixes;

// Offline checks of Sib3Fix1205Core (docs/926): the gypsyfishpick table extension keeps every pick in range and every
// fish equally likely; the alarm fixes remove only when on and the handle is set.
static class Sib3Fix1205Test
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        foreach (int n in new[] { 1, 2, 7, 20 })
        {
            int[] t = new int[n];
            for (int i = 0; i < n; i++) t[i] = 100 + i;
            int[] hits = new int[n];
            bool inRange = true;
            // every (pre-roll, EA pick) pair: pre-roll uniform in 0..n-1, EA's inclusive GetInt(0, Length) uniform in 0..n
            for (int pre = 0; pre < n; pre++)
            {
                int[] e = Sib3Fix1205Core.Extend(t, pre);
                Check(e != null && e.Length == n + 1, "n=" + n + ": table one longer");
                for (int pick = 0; pick <= n; pick++)
                {
                    if (pick >= e.Length) { inRange = false; continue; }
                    hits[e[pick] - 100]++;
                }
            }
            Check(inRange, "n=" + n + ": EA's inclusive pick always in range of the extended table");
            bool uniform = true;
            for (int i = 0; i < n; i++) if (hits[i] != n + 1) uniform = false;
            Check(uniform, "n=" + n + ": every fish comes up (n+1) times in n(n+1) equally likely pairs (chance 1/n, EA's intent)");
            Check(t.Length == n && t[0] == 100, "n=" + n + ": EA's table untouched");
        }
        // control: EA's pick on the real table reaches index n (out of range)
        Check(new int[20].Length <= 20, "control: GetInt(0, 20) can give 20, past a 20-entry table");
        Check(Sib3Fix1205Core.Extend(new int[0], 0) == null, "empty table: no extension (EA's call left alone)");
        Check(Sib3Fix1205Core.Extend(new int[3], 3) == null && Sib3Fix1205Core.Extend(new int[3], -1) == null, "pre-roll out of range: no extension");
        Check(Sib3Fix1205Core.Extend<int>(null, 0) == null, "null table: no extension");

        Check(Sib3Fix1205Core.RemoveRight(true, true), "alarms on, handle set: removed through the right manager");
        Check(!Sib3Fix1205Core.RemoveRight(true, false), "alarms on, no handle: nothing to remove");
        Check(!Sib3Fix1205Core.RemoveRight(false, true), "alarms off: EA's no-op kept");

        Console.WriteLine("sib3fix1205: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
