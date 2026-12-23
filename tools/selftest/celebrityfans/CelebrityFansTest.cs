using System;
using Ts3Fixes;

// Offline self-check of CelebrityFansCore (docs/701).
static class CelebrityFansTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // celebwaitreact: only an entry with nothing pending is stale
        Check(CelebrityFansCore.WaitStale(true, false, false), "refused boo / cheer / skipped photo: stale");
        Check(!CelebrityFansCore.WaitStale(true, true, false), "reaction still queued: kept (its callback takes it off)");
        Check(!CelebrityFansCore.WaitStale(true, false, true), "autograph / photo on the celebrity pending: kept (its Cleanup takes it off)");
        Check(!CelebrityFansCore.HhGate(true, true) && CelebrityFansCore.HhGate(true, false) && !CelebrityFansCore.HhGate(false, false), "save-data fix keeps the household gate closed, others follow the base switch");
        Check(!CelebrityFansCore.WaitStale(false, false, false), "not on the list: nothing to clear");

        // autographfan: the test follows the autographer, not the fan
        Check(CelebrityFansCore.AskTest(true), "autographer can sign: ask passes");
        Check(!CelebrityFansCore.AskTest(false), "autographer cannot sign: ask fails");

        // follow end: individual asks only, autographer gone or in a rabbit hole
        Check(CelebrityFansCore.FollowEnds(true, true, false), "individual, autographer gone: ends");
        Check(CelebrityFansCore.FollowEnds(true, false, true), "individual, autographer in a rabbit hole: ends");
        Check(!CelebrityFansCore.FollowEnds(true, false, false), "individual, autographer here: EA's loop");
        Check(!CelebrityFansCore.FollowEnds(false, true, true), "session ask: left to the situation");

        // celebimpress: only a celebrity out of SocializingPosture; hh needs the base switch
        Check(CelebrityFansCore.ImpressScope(false, false, true, true) == CelebrityFansCore.kNone, "standing paired social (SocializingPosture): EA's body");
        Check(CelebrityFansCore.ImpressScope(true, false, true, false) == CelebrityFansCore.kGo, "seated NPC pair, on: meter skipped");
        Check(CelebrityFansCore.ImpressScope(true, false, false, false) == CelebrityFansCore.kWould, "seated NPC pair, off: would");
        Check(CelebrityFansCore.ImpressScope(true, true, true, false) == CelebrityFansCore.kExempt, "household Sim, hh off: exempt");
        Check(CelebrityFansCore.ImpressScope(true, true, true, true) == CelebrityFansCore.kGo, "household Sim, both on: meter skipped");
        Check(CelebrityFansCore.ImpressScope(true, true, false, true) == CelebrityFansCore.kWould, "hh alone does nothing: would");

        Console.WriteLine(sFails == 0 ? "celebrityfans selftest: ok" : "celebrityfans selftest: " + sFails + " failures");
        if (sFails != 0) Environment.Exit(1);
    }
}
