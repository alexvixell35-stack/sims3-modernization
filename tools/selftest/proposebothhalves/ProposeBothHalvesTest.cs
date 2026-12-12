using System;
using Ts3Fixes;

// Offline checks of ProposeBothHalvesCore (proposebothhalves, docs/2000).
static class ProposeBothHalvesTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // IsCase: the propose outcome states only
        Check(ProposeBothHalvesCore.IsCase("Propose Marriage", "Accept"), "Accept is a case");
        Check(ProposeBothHalvesCore.IsCase("Propose Marriage", "Reject"), "Reject is a case");
        Check(ProposeBothHalvesCore.IsCase("Propose Marriage", "HarshReject"), "HarshReject is a case");
        Check(!ProposeBothHalvesCore.IsCase("Propose Marriage", "init"), "the init request is not");
        Check(!ProposeBothHalvesCore.IsCase("Propose Marriage", null), "no state is not");
        Check(!ProposeBothHalvesCore.IsCase("Propose Marriage", ""), "empty state is not");
        Check(!ProposeBothHalvesCore.IsCase("Chat", "Accept"), "another social is not");
        Check(!ProposeBothHalvesCore.IsCase(null, "Accept"), "no key is not");

        // BodyClip
        Check(ProposeBothHalvesCore.BodyClip(10000, 10000), "smc priority counts");
        Check(ProposeBothHalvesCore.BodyClip(15000, 20000), "normal-plus counts");
        Check(ProposeBothHalvesCore.BodyClip(20000, 20000), "a higher smc priority counts");
        Check(!ProposeBothHalvesCore.BodyClip(17500, 10000), "facial idle does not");
        Check(!ProposeBothHalvesCore.BodyClip(60000, 10000), "look-at does not");
        Check(!ProposeBothHalvesCore.BodyClip(30000, 10000), "carry does not");
        Check(!ProposeBothHalvesCore.BodyClip(6000, 10000), "low does not");
        Check(ProposeBothHalvesCore.BodyClip(9999 + 1, 15000), "10000 edge counts");
        Check(!ProposeBothHalvesCore.BodyClip(9999, 15000), "9999 does not");

        // NewClips
        string[] o = new string[4];
        Check(ProposeBothHalvesCore.NewClips(new[] { "idle" }, new[] { "idle", "propose_x" }, new[] { 10000, 10000 }, 10000, o) == 1 && o[0] == "propose_x", "one new body clip");
        Check(ProposeBothHalvesCore.NewClips(new[] { "idle" }, new[] { "idle" }, new[] { 10000 }, 10000, null) == 0, "only the old clip: none");
        Check(ProposeBothHalvesCore.NewClips(null, new[] { "propose_x" }, new[] { 10000 }, 10000, null) == 1, "no before list: new");
        Check(ProposeBothHalvesCore.NewClips(new string[0], new[] { "blink" }, new[] { 17500 }, 10000, null) == 0, "a new facial clip: none");
        Check(ProposeBothHalvesCore.NewClips(new string[0], new string[] { null }, new[] { 10000 }, 10000, null) == 0, "a null name: none");
        Check(ProposeBothHalvesCore.NewClips(new string[0], new[] { "a", "b" }, new[] { 10000 }, 10000, null) == 1, "short priority list: bounded");
        Check(ProposeBothHalvesCore.NewClips(new string[0], null, null, 10000, null) == 0, "no clips: none");
        string[] small = new string[1];
        Check(ProposeBothHalvesCore.NewClips(new string[0], new[] { "a", "b" }, new[] { 10000, 10000 }, 10000, small) == 2 && small[0] == "a", "outNames bounded, count full");

        // Decide
        Check(ProposeBothHalvesCore.Decide(true, 1) == ProposeBothHalvesCore.kWait, "on with a clip waits");
        Check(ProposeBothHalvesCore.Decide(false, 1) == ProposeBothHalvesCore.kWould, "off with a clip: would");
        Check(ProposeBothHalvesCore.Decide(true, 0) == ProposeBothHalvesCore.kNoClip, "on, proposer done: no wait");
        Check(ProposeBothHalvesCore.Decide(false, 0) == ProposeBothHalvesCore.kNoClip, "off, proposer done: no clip");

        // Step
        Check(ProposeBothHalvesCore.Step(true, false, false, 1) == ProposeBothHalvesCore.kGoOn, "clip live: go on");
        Check(ProposeBothHalvesCore.Step(false, false, false, 1) == ProposeBothHalvesCore.kEnded, "clip over: ended");
        Check(ProposeBothHalvesCore.Step(true, false, false, ProposeBothHalvesCore.kCapTicks - 1) == ProposeBothHalvesCore.kGoOn, "below cap: go on");
        Check(ProposeBothHalvesCore.Step(true, false, false, ProposeBothHalvesCore.kCapTicks) == ProposeBothHalvesCore.kCap, "at cap: cap");
        Check(ProposeBothHalvesCore.Step(true, true, false, 1) == ProposeBothHalvesCore.kExit, "exit reason: exit");
        Check(ProposeBothHalvesCore.Step(false, true, false, 1) == ProposeBothHalvesCore.kExit, "exit before ended");
        Check(ProposeBothHalvesCore.Step(true, false, true, 1) == ProposeBothHalvesCore.kExit, "gone: exit");
        Check(ProposeBothHalvesCore.Step(true, true, true, ProposeBothHalvesCore.kCapTicks) == ProposeBothHalvesCore.kExit, "gone before cap");
        Check(ProposeBothHalvesCore.kCapTicks > 0 && ProposeBothHalvesCore.kCapTicks <= 750, "cap bounded (<= ~20 s)");
        // a full wait always ends
        int t = 0, why = ProposeBothHalvesCore.kGoOn;
        while (why == ProposeBothHalvesCore.kGoOn && t < 100000) { t++; why = ProposeBothHalvesCore.Step(true, false, false, t); }
        Check(why == ProposeBothHalvesCore.kCap && t == ProposeBothHalvesCore.kCapTicks, "a clip that never ends stops at the cap");

        // Cut
        Check(ProposeBothHalvesCore.Cut(true, true), "live at dispose: cut");
        Check(!ProposeBothHalvesCore.Cut(false, true), "ended before dispose: not cut");
        Check(!ProposeBothHalvesCore.Cut(true, false), "no dispose seen: not cut");

        Console.WriteLine((sFail == 0 ? "OK" : "FAIL") + " proposebothhalves selftest: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
