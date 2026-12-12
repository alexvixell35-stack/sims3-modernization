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

        // PbhEventLog: StateEntered(state), then AnimationDone(actor) or a became-idle pair (11 actor, then state)
        const uint X = 0x11u, Y = 0x22u, S = 0x33u, L = 0x44u;
        PbhEventLog g = new PbhEventLog();
        Check(g.DoneAt(Y, S) == -1 && g.EnteredAt(S) == -1, "empty log: nothing");
        g.Feed(PbhEventLog.kEntered, L, 1); g.Feed(PbhEventLog.kAnimDone, X, 2); g.Feed(PbhEventLog.kAnimDone, Y, 3);  // loop state
        Check(g.DoneAt(X, S) == -1 && g.DoneAt(X, L) == 2, "done in another state does not count");
        g.Feed(PbhEventLog.kAnimDone, X, 4);   // before the outcome state was entered
        Check(g.DoneAt(X, S) == -1, "anim done before the state was entered does not count");
        g.Feed(PbhEventLog.kEntered, S, 5);
        Check(g.EnteredAt(S) == 5 && g.DoneAt(Y, S) == -1, "entered, nobody done yet");
        g.Feed(PbhEventLog.kHeartbeat, 0u, 6); g.Feed(PbhEventLog.kMessage, 9u, 6);
        Check(g.Count == 5 && g.Total == 7 && g.SubCount(PbhEventLog.kHeartbeat) == 1 && g.SubCount(PbhEventLog.kMessage) == 1, "heartbeats and messages counted, not stored");
        g.Feed(PbhEventLog.kAnimDone, Y, 7);
        Check(g.DoneAt(Y, S) == 7, "partner done");
        Check(g.DoneAt(X, S) == -1, "partner done is not proposer done");
        g.Feed(PbhEventLog.kAnimDone, X, 9); g.Feed(PbhEventLog.kAnimDone, X, 12);
        Check(g.DoneAt(X, S) == 9, "first proposer done wins");
        Check(g.SubCount(99u) == 0, "an out-of-range subtype counts 0");
        PbhEventLog w = new PbhEventLog();
        w.Feed(PbhEventLog.kEntered, S, 3); w.Feed(PbhEventLog.kAnimDone, PbhEventLog.kSynchronized, 4);
        Check(w.DoneAt(X, S) == 4 && w.DoneAt(Y, S) == 4, "wildcard actor counts for both");
        PbhEventLog i2 = new PbhEventLog();
        i2.Feed(PbhEventLog.kEntered, S, 1); i2.Feed(PbhEventLog.kBecameIdle, X, 6); i2.Feed(1u, S, 6);
        i2.Feed(PbhEventLog.kBecameIdle, Y, 7); i2.Feed(1u, L, 7);
        Check(i2.DoneAt(X, S) == 6, "became-idle pair in the state counts");
        Check(i2.DoneAt(Y, S) == -1, "became-idle pair in another state does not");
        PbhEventLog i3 = new PbhEventLog();
        i3.Feed(PbhEventLog.kEntered, S, 1); i3.Feed(PbhEventLog.kBecameIdle, X, 6);
        Check(i3.DoneAt(X, S) == -1, "a became-idle without its state event does not count");
        PbhEventLog f = new PbhEventLog();
        for (int k = 0; k < 200; k++) f.Feed(PbhEventLog.kAnimDone, X, k);
        f.Feed(PbhEventLog.kEntered, S, 300); f.Feed(PbhEventLog.kAnimDone, Y, 301);
        Check(f.Count == 128 && f.Dropped == 74 && f.DoneAt(Y, S) == -1 && f.Total == 202, "log bounded, drops counted");

        Console.WriteLine((sFail == 0 ? "OK" : "FAIL") + " proposebothhalves selftest: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
