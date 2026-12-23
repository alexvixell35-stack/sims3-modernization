using System;
using Ts3Fixes;

// Offline checks of StairChainCore (stairchain, docs/877).
static class StairChainTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // the walk after flight 1 is the approach to flight 2
        Check(StairChainCore.IsChainNext(true, true, false, 0f, 3f), "path length 0: still a chained next flight");
        Check(StairChainCore.IsChainedApproach(true, true, 0.5f, 0.5f), "exactly at the gap limit: chained approach");
        Check(StairChainCore.KeepRecord(true) && !StairChainCore.KeepRecord(false), "carried exit record: kept only for a live Sim (#957)");
        Check(StairChainCore.IsChainNext(true, true, false, 1.8f, 3f), "next flight 1.8 m away: chained");
        Check(StairChainCore.IsChainNext(true, true, false, 3f, 3f), "at the limit: chained");
        Check(!StairChainCore.IsChainNext(true, true, false, 3.1f, 3f), "farther: not chained");
        Check(!StairChainCore.IsChainNext(true, true, true, 1f, 3f), "same flight back: not chained");
        Check(!StairChainCore.IsChainNext(true, false, false, 1f, 3f), "ladder or spiral next: not chained");
        Check(!StairChainCore.IsChainNext(false, false, false, 1f, 3f), "plain walk next: not chained");
        Check(!StairChainCore.IsChainNext(true, true, false, -1f, 3f), "no length: not chained");
        // flight 2's approach right after flight 1
        Check(StairChainCore.IsChainedApproach(true, true, 0f, 0.5f), "right after: chained approach");
        Check(StairChainCore.IsChainedApproach(true, true, 0.27f, 0.5f), "one clock step later: chained approach");
        Check(!StairChainCore.IsChainedApproach(true, true, 0.8f, 0.5f), "a wait between: not chained");
        Check(!StairChainCore.IsChainedApproach(true, false, 0f, 0.5f), "flight 1 not ended: not chained");
        Check(!StairChainCore.IsChainedApproach(false, true, 0f, 0.5f), "flight 1 had another next path: not chained");
        Check(!StairChainCore.IsChainedApproach(true, true, -1f, 0.5f), "clock went back: not chained");
        // decisions
        Check(StairChainCore.Decide(true, true, true) == StairChainCore.kGo, "on, in scope: go");
        Check(StairChainCore.Decide(false, true, true) == StairChainCore.kWould, "off: would");
        Check(StairChainCore.Decide(false, false, true) == StairChainCore.kWould, "off and household: would (base gate first)");
        Check(StairChainCore.Decide(true, false, true) == StairChainCore.kExempt, "household without stairchainhh: exempt");
        Check(StairChainCore.Decide(true, true, false) == StairChainCore.kNo, "not chained: nothing");
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
