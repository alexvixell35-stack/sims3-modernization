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

        // Decide
        Check(ProposeBothHalvesCore.Decide(true, true, false) == ProposeBothHalvesCore.kWait, "on, partner idle, proposer not: wait");
        Check(ProposeBothHalvesCore.Decide(false, true, false) == ProposeBothHalvesCore.kWould, "off: would");
        Check(ProposeBothHalvesCore.Decide(true, true, true) == ProposeBothHalvesCore.kDone, "proposer done first: no wait");
        Check(ProposeBothHalvesCore.Decide(false, true, true) == ProposeBothHalvesCore.kDone, "off, proposer done first");
        Check(ProposeBothHalvesCore.Decide(true, false, false) == ProposeBothHalvesCore.kNoSignal, "no partner idle: no signal, no wait");
        Check(ProposeBothHalvesCore.Decide(true, false, true) == ProposeBothHalvesCore.kNoSignal, "no partner idle wins");

        // Step
        Check(ProposeBothHalvesCore.Step(false, false, false, 1) == ProposeBothHalvesCore.kGoOn, "proposer busy: go on");
        Check(ProposeBothHalvesCore.Step(true, false, false, 1) == ProposeBothHalvesCore.kEnded, "proposer idle: ended");
        Check(ProposeBothHalvesCore.Step(false, false, false, ProposeBothHalvesCore.kCapTicks - 1) == ProposeBothHalvesCore.kGoOn, "below cap: go on");
        Check(ProposeBothHalvesCore.Step(false, false, false, ProposeBothHalvesCore.kCapTicks) == ProposeBothHalvesCore.kCap, "at cap: cap");
        Check(ProposeBothHalvesCore.Step(false, true, false, 1) == ProposeBothHalvesCore.kExit, "exit reason: exit");
        Check(ProposeBothHalvesCore.Step(true, true, false, 1) == ProposeBothHalvesCore.kExit, "exit before ended");
        Check(ProposeBothHalvesCore.Step(false, false, true, 1) == ProposeBothHalvesCore.kExit, "gone: exit");
        Check(ProposeBothHalvesCore.Step(false, true, true, ProposeBothHalvesCore.kCapTicks) == ProposeBothHalvesCore.kExit, "gone before cap");
        Check(ProposeBothHalvesCore.kCapTicks > 0 && ProposeBothHalvesCore.kCapTicks <= 750, "cap bounded (<= ~20 s)");
        int t = 0, why = ProposeBothHalvesCore.kGoOn;
        while (why == ProposeBothHalvesCore.kGoOn && t < 100000) { t++; why = ProposeBothHalvesCore.Step(false, false, false, t); }
        Check(why == ProposeBothHalvesCore.kCap && t == ProposeBothHalvesCore.kCapTicks, "a proposer that never goes idle stops at the cap");

        // Cut
        Check(ProposeBothHalvesCore.Cut(true, false, true) == ProposeBothHalvesCore.kCutYes, "partner idle, proposer never, disposed: cut");
        Check(ProposeBothHalvesCore.Cut(true, true, true) == ProposeBothHalvesCore.kCutNo, "proposer idle before dispose: not cut");
        Check(ProposeBothHalvesCore.Cut(false, false, true) == ProposeBothHalvesCore.kCutUnknown, "no partner idle: unknown");
        Check(ProposeBothHalvesCore.Cut(true, false, false) == ProposeBothHalvesCore.kCutUnknown, "no dispose: unknown");

        // PbhIdleLog: pairs of (subtype 11, actor) then (any subtype, state)
        const uint X = 0x11u, Y = 0x22u, S = 0x33u, L = 0x44u;
        PbhIdleLog g = new PbhIdleLog();
        Check(g.IdleAt(Y, S) == -1, "empty log: never");
        g.Feed(3u, S, 1);                      // state entered, not idle
        g.Feed(PbhIdleLog.kBecameIdle, X, 2); g.Feed(2u, L, 2);   // x idle in the loop state
        Check(g.Count == 1 && g.IdleAt(X, L) == 2 && g.IdleAt(X, S) == -1, "idle in another state does not count");
        g.Feed(PbhIdleLog.kBecameIdle, Y, 7); g.Feed(11u, S, 7);  // the follow-up's own subtype does not matter
        Check(g.IdleAt(Y, S) == 7, "partner idle in the state");
        Check(g.IdleAt(X, S) == -1, "partner idle is not proposer idle");
        g.Feed(5u, 9u, 8);                     // an unrelated event alone is not recorded
        Check(g.Count == 2, "a lone event is not an idle pair");
        g.Feed(PbhIdleLog.kBecameIdle, X, 9); g.Feed(1u, S, 9);
        g.Feed(PbhIdleLog.kBecameIdle, X, 12); g.Feed(1u, S, 12);
        Check(g.IdleAt(X, S) == 9, "first proposer idle wins");
        PbhIdleLog w = new PbhIdleLog();
        w.Feed(PbhIdleLog.kBecameIdle, PbhIdleLog.kAnyActor, 4); w.Feed(1u, S, 4);
        Check(w.IdleAt(X, S) == 4 && w.IdleAt(Y, S) == 4, "wildcard actor counts for both");
        PbhIdleLog f = new PbhIdleLog();
        for (int i = 0; i < 100; i++) { f.Feed(PbhIdleLog.kBecameIdle, X, i); f.Feed(1u, L, i); }
        f.Feed(PbhIdleLog.kBecameIdle, Y, 200); f.Feed(1u, S, 200);
        Check(f.Count == 32 && f.IdleAt(Y, S) == -1, "log bounded");

        Console.WriteLine((sFail == 0 ? "OK" : "FAIL") + " proposebothhalves selftest: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
