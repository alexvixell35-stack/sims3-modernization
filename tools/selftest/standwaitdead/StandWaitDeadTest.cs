// Usage: node tools/selftest/standwaitdead/run.ts  (compiles this with mods/ts3fixes/src/StandWaitDeadCore.cs)
// Offline self-check of StandWaitDeadCore.cs (docs/686 §7b): which plan answers waiting cannot change, the end decision,
// the clip rule, and a model of the two logged waits run cycle by cycle against the game's 20-minute wait. Exit 1 on failure.
using System;
using Ts3Fixes;

static class StandWaitDeadTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    const int N = 2;
    const int ND = StandWaitDeadCore.kAnsNoDest, NP = StandWaitDeadCore.kAnsNoPath, OT = StandWaitDeadCore.kAnsOther;

    static void Answers()
    {
        Check(StandWaitDeadCore.Answer(true, false, true) == ND && StandWaitDeadCore.Answer(true, false, false) == ND, "no destination: dead whatever the blocker");
        Check(StandWaitDeadCore.Answer(false, true, true) == NP, "no path, no blocker: dead");
        Check(StandWaitDeadCore.Answer(false, true, false) == OT, "no path with a blocker (a Sim, an object): the game's wait");
        Check(StandWaitDeadCore.Answer(false, false, true) == OT, "another failure (portal locked, aborted): not ours");
        Check(StandWaitDeadCore.kAnsNames.Length == 3 && StandWaitDeadCore.kEndNames.Length == 3, "a name per answer and end");
    }

    static void Decisions()
    {
        Check(StandWaitDeadCore.Decide(OT, 9, N, true, false, false, true, true) == StandWaitDeadCore.kKeep, "a Sim blocker: wait");
        Check(StandWaitDeadCore.Decide(ND, 1, N, true, false, false, true, true) == StandWaitDeadCore.kKeep, "first dead cycle: wait");
        Check(StandWaitDeadCore.Decide(ND, N, N, true, false, false, true, true) == StandWaitDeadCore.kEnd, "confirmed, N in a row: end");
        Check(StandWaitDeadCore.Decide(ND, N, 0, true, false, false, true, true) == StandWaitDeadCore.kKeep, "0 cycles = never");
        Check(StandWaitDeadCore.Decide(NP, N, N, false, false, false, true, true) == StandWaitDeadCore.kProbe, "unconfirmed: one plan without people");
        Check(StandWaitDeadCore.Decide(NP, N + 3, N, false, true, false, true, true) == StandWaitDeadCore.kKeep, "probe found a way: the game's wait, no second probe");
        Check(StandWaitDeadCore.Decide(ND, N, N, true, false, true, true, true) == StandWaitDeadCore.kHeld, "baby/toddler target: cribwait's case kept");
        Check(StandWaitDeadCore.Decide(ND, N, N, true, false, false, true, false) == StandWaitDeadCore.kExempt, "household without standwaitdeadhh: exempt");
        Check(StandWaitDeadCore.Decide(ND, N, N, true, false, false, false, true) == StandWaitDeadCore.kWould, "off: would end");
        Check(StandWaitDeadCore.Decide(ND, N, N, false, false, false, false, true) == StandWaitDeadCore.kWouldProbe, "off, unconfirmed: would plan, no plan run");
        Check(StandWaitDeadCore.Decide(ND, N, N, true, false, false, false, false) == StandWaitDeadCore.kWould, "off: the base switch gates the household one");
    }

    static void Clips()
    {
        Check(StandWaitDeadCore.Clip(true, true, false, true, 3f, 2.5f, false, false, false), "unseen townie after the grace: clip");
        Check(!StandWaitDeadCore.Clip(false, true, false, true, 3f, 2.5f, false, false, false), "clip off");
        Check(!StandWaitDeadCore.Clip(true, false, false, true, 3f, 2.5f, false, false, false), "seen or household: no clip");
        Check(!StandWaitDeadCore.Clip(true, true, true, true, 3f, 2.5f, false, false, false), "a player's order: no clip");
        Check(!StandWaitDeadCore.Clip(true, true, false, false, 3f, 2.5f, false, false, false), "no goal: no clip");
        Check(!StandWaitDeadCore.Clip(true, true, false, true, 2f, 2.5f, false, false, false), "inside the grace: no clip");
        Check(!StandWaitDeadCore.Clip(true, true, false, true, float.NaN, 2.5f, false, false, false), "unknown time: no clip");
        Check(!StandWaitDeadCore.Clip(true, true, false, true, 3f, 2.5f, true, false, false), "a Sim on the goal: no clip");
        Check(!StandWaitDeadCore.Clip(true, true, false, true, 3f, 2.5f, false, true, false), "crib at the goal: no clip");
        Check(!StandWaitDeadCore.Clip(true, true, false, true, 3f, 2.5f, false, false, true), "player's door lock: no clip");
        // review r6 F1: the snap is bounded; hand mutants: drop sameLotLevel / goalRoutable / the distance test / walkEndsOnSim -> one of these fails
        float sm = StandWaitDeadCore.kSnapMax;
        Check(StandWaitDeadCore.Move(true, true, 1f, false, false) == StandWaitDeadCore.kMoveSnap, "near, same lot and level, routable: snap");
        Check(StandWaitDeadCore.Move(true, true, sm, true, false) == StandWaitDeadCore.kMoveSnap, "at the bound: snap (no walk needed)");
        Check(StandWaitDeadCore.Move(false, true, 1f, false, false) == StandWaitDeadCore.kMoveNone, "other lot or level: no snap");
        Check(StandWaitDeadCore.Move(true, false, 1f, false, false) == StandWaitDeadCore.kMoveNone, "goal not routable: no snap");
        Check(StandWaitDeadCore.Move(true, true, sm + 0.01f, false, false) == StandWaitDeadCore.kMoveNone, "past the bound: no snap");
        Check(StandWaitDeadCore.Move(true, true, float.NaN, false, false) == StandWaitDeadCore.kMoveNone, "unknown distance: no snap");
        Check(StandWaitDeadCore.Move(true, true, 40f, true, false) == StandWaitDeadCore.kMoveWalk, "far goal: a walk through objects, not a snap");
        Check(StandWaitDeadCore.Move(false, false, 40f, true, false) == StandWaitDeadCore.kMoveWalk, "other lot: a walk when one plans");
        Check(StandWaitDeadCore.Move(true, true, 40f, true, true) == StandWaitDeadCore.kMoveNone, "the walk ends on a Sim: no clip");
        Check(StandWaitDeadCore.Move(true, true, 40f, false, false) == StandWaitDeadCore.kMoveNone, "no walk planned: no clip");
        Check(sm >= 2f && sm <= 4f, "snap bound is 2-4 m");
        // review r6 F2; hand mutants: drop any one of the three terms -> its case fails
        Check(!StandWaitDeadCore.Closed(false, 0, 0), "open room, no locked door in the plan, no privacy: open");
        Check(StandWaitDeadCore.Closed(true, 0, 0), "goal room closed by the player's locks");
        Check(StandWaitDeadCore.Closed(false, 1, 0), "a door refused the Sim in the plan (outer door of an inner room)");
        Check(StandWaitDeadCore.Closed(false, 0, 1), "a privacy situation of the goal room holds for the Sim");
        Check(!StandWaitDeadCore.Clip(true, true, false, true, 3f, 2.5f, false, false, StandWaitDeadCore.Closed(false, 2, 0)), "locked door in the plan: no clip");
    }

    // The logged waits: cycles of ~1.6 sim-min until EA's 20 sim-min timeout; returns the cycle the wait ends in (0 = timeout).
    static int Model(int[] answers, bool[] confirmedBy, bool fixOn, bool inScope)
    {
        int run = 0; bool confirmed = false, probed = false;
        for (int i = 0; i < answers.Length; i++)
        {
            if (answers[i] == OT) { run = 0; continue; }
            run++;
            if (confirmedBy[i]) confirmed = true;
            int d = StandWaitDeadCore.Decide(answers[i], run, N, confirmed, probed, false, fixOn, inScope);
            if (d == StandWaitDeadCore.kProbe) { probed = true; confirmed = true; d = StandWaitDeadCore.kEnd; }  // the probe failed too
            if (d == StandWaitDeadCore.kEnd) return i + 1;
        }
        return 0;
    }

    static void Logged()
    {
        // s2784 Matteo Torres: 9 of 10 blocked, NoPath blocker None, unseenrelax's plan without people failed each cycle
        int[] a = { NP, NP, NP, NP, NP, NP, NP, NP, NP, OT };
        bool[] u = { true, true, true, true, true, true, true, true, true, false };
        Check(Model(a, u, true, true) == 2, "unseen townie: ends in cycle 2 (was 20.8 sim-min)");
        Check(Model(a, u, false, true) == 0, "off: the game's timeout");
        // s2784 Martina Collins (household): 13 of 14 NoDestinationSpecified, no unseenrelax (household): our probe confirms
        int[] b = new int[14]; bool[] n = new bool[14];
        for (int i = 0; i < 14; i++) b[i] = i == 5 ? OT : ND;
        Check(Model(b, n, true, true) == 2, "household with standwaitdeadhh: ends in cycle 2 (was 21.6 sim-min)");
        Check(Model(b, n, true, false) == 0, "household without standwaitdeadhh: the game's wait");
        // a Sim blocker the whole time: never ends early
        int[] c = { OT, OT, OT, OT };
        Check(Model(c, new bool[4], true, true) == 0, "Sims in the way: the game's wait");
        // dead answers that alternate with a Sim blocker never run N in a row
        int[] e = { ND, OT, ND, OT, ND };
        Check(Model(e, new bool[5], true, true) == 0, "not in a row: the game's wait");
    }

    static int Main()
    {
        Answers(); Decisions(); Clips(); Logged();
        Console.WriteLine(sFails == 0 ? "standwaitdead selftest: all ok" : "standwaitdead selftest: " + sFails + " failed");
        return sFails == 0 ? 0 : 1;
    }
}
