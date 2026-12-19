using System;
using Ts3Fixes;

// Offline checks of BfsCore (burglarfightspot, docs/2162).
static class BurglarFightSpotTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Decide(on, current, waiting, burglarPlayer, phase, walkLive, ticks)
        Check(BfsCore.Decide(true, true, true, false, 0, false, 0) == BfsCore.Walk, "first retry of a waiting burglar: look for a spot");
        Check(BfsCore.Decide(false, true, true, false, 0, false, 0) == BfsCore.Pass, "switch off: EA");
        Check(BfsCore.Decide(true, false, true, false, 0, false, 0) == BfsCore.Pass, "state moved on: EA");
        Check(BfsCore.Decide(true, true, false, false, 0, false, 0) == BfsCore.Pass, "burglar not in WaitToBeFought: EA");
        Check(BfsCore.Decide(true, true, true, true, 0, false, 0) == BfsCore.Pass, "household burglar: EA");
        Check(BfsCore.Decide(true, true, true, false, 1, true, 0) == BfsCore.Wait, "walk running: EA's retry put off");
        Check(BfsCore.Decide(true, true, true, false, 1, true, BfsCore.kMaxWaitTicks - 1) == BfsCore.Wait, "below the cap: still waits");
        Check(BfsCore.Decide(true, true, true, false, 1, true, BfsCore.kMaxWaitTicks) == BfsCore.Pass, "cap reached: EA's retry");
        Check(BfsCore.Decide(true, true, true, false, 1, false, 0) == BfsCore.Pass, "walk over: EA's retry");
        Check(BfsCore.Decide(true, false, true, false, 1, true, 0) == BfsCore.Pass, "walk running but state moved on: EA");
        Check(BfsCore.Decide(false, true, true, false, 1, true, 0) == BfsCore.Pass, "switch turned off mid-walk: EA");
        Check(BfsCore.kMaxWaitTicks > 0 && BfsCore.kMaxWaitTicks <= 15, "wait cap bounded");
        // SpotOk(sameLot, sameLevel, distance, simAtEnd, cribNear, eaFitsThere)
        Check(BfsCore.SpotOk(true, true, 2f, false, false, true), "a free spot 2 m away on the same level");
        Check(!BfsCore.SpotOk(false, true, 2f, false, false, true), "other lot refused");
        Check(!BfsCore.SpotOk(true, false, 2f, false, false, true), "other level refused");
        Check(!BfsCore.SpotOk(true, true, 0.1f, false, false, true), "no real move refused");
        Check(!BfsCore.SpotOk(true, true, 8.5f, false, false, true), "past EA's 8 m radius refused");
        Check(BfsCore.SpotOk(true, true, 8f, false, false, true), "EA's radius itself allowed");
        Check(!BfsCore.SpotOk(true, true, 2f, true, false, true), "never end on a Sim");
        Check(!BfsCore.SpotOk(true, true, 2f, false, true, true), "never end in or by a crib");
        Check(!BfsCore.SpotOk(true, true, 2f, false, false, false), "EA's jig test must pass at the end");
        Check(BfsCore.Walks(false, true), "jig does not fit here, spot ok: walk");
        Check(!BfsCore.Walks(true, true), "jig fits here: the failure was something else, EA");
        Check(!BfsCore.Walks(false, false), "no good spot: EA");
        Console.WriteLine("burglarfightspot: " + (sRun - sFail) + "/" + sRun + " checks passed");
        return sFail == 0 ? 0 : 1;
    }
}
