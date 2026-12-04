// Usage: node tools/selftest/lanegone/run.ts  (compiles this with mods/ts3fixes/src/LaneGoneCore.cs)
// Offline self-check of LaneGoneCore.cs (docs/989): a lane row is stale only when its holder's native object is gone;
// rows are freed only with the switch on and the asking Sim in scope. Exit code 1 on failure.
using System;
using Ts3Fixes;

static class LaneGoneTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static int Main()
    {
        Check(LaneGoneCore.Stale(true, false, false), "holder's object gone: stale");
        Check(!LaneGoneCore.Stale(true, false, true), "holder's object exists: kept (also a Sim EA calls destroyed by its description link)");
        Check(!LaneGoneCore.Stale(true, true, false), "the asker's own row: never stale");
        Check(!LaneGoneCore.Stale(false, false, false), "unreadable holder: kept");
        for (int on = 0; on < 2; on++)
            for (int scope = 0; scope < 2; scope++)
            {
                Check(LaneGoneCore.Decide(0, on == 1, scope == 1) == LaneGoneCore.kKeep, "no stale row: the refusal stands (on " + on + ", scope " + scope + ")");
                Check(LaneGoneCore.Decide(-1, on == 1, scope == 1) == LaneGoneCore.kKeep, "negative count: kept");
            }
        Check(LaneGoneCore.Decide(1, false, true) == LaneGoneCore.kWould, "off: would");
        Check(LaneGoneCore.Decide(2, false, false) == LaneGoneCore.kWould, "off, out of scope: would (compare mode counts both)");
        Check(LaneGoneCore.Decide(1, true, false) == LaneGoneCore.kExempt, "on, household asker without the hh switch: exempt");
        Check(LaneGoneCore.Decide(3, true, true) == LaneGoneCore.kFree, "on, in scope: rows freed");
        Console.WriteLine(sFails == 0 ? "lanegone selftest: ok" : "lanegone selftest: " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}
