// Usage: node tools/selftest/lanewaitspot/run.ts  (compiles this with mods/ts3fixes/src/LaneWaitSpotCore.cs)
// Offline self-check of LaneWaitSpotCore.cs (docs/686 §49): a lane wait whose waiting-spot walk failed is kept in place
// only with the switch on and the Sim in scope; a working walk is never touched. Exit code 1 on failure.
using System;
using Ts3Fixes;

static class LaneWaitSpotTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static int Main()
    {
        for (int on = 0; on < 2; on++)
            for (int scope = 0; scope < 2; scope++)
                Check(LaneWaitSpotCore.Decide(false, on == 1, scope == 1) == LaneWaitSpotCore.kKeep, "walk works: kept (on " + on + ", scope " + scope + ")");
        Check(LaneWaitSpotCore.Decide(true, false, true) == LaneWaitSpotCore.kWould, "off: would");
        Check(LaneWaitSpotCore.Decide(true, false, false) == LaneWaitSpotCore.kWould, "off, out of scope: would (compare mode counts both)");
        Check(LaneWaitSpotCore.Decide(true, true, false) == LaneWaitSpotCore.kExempt, "on, household without the hh switch: exempt");
        Check(LaneWaitSpotCore.Decide(true, true, true) == LaneWaitSpotCore.kStay, "on, in scope: waits where it stands");
        Console.WriteLine(sFails == 0 ? "lanewaitspot selftest: ok" : "lanewaitspot selftest: " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}
