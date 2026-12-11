// Usage: node tools/selftest/standwaitlane/run.ts  (compiles this with StandWaitLaneCore.cs and StandWaitCore.cs)
// Offline self-check of the docs/686 §7c lane-end rule: when the cycle is the shape, which lane holders are taken, and a
// model of the Collins deadlock (two waiters, each on the far lane end of the other's door) run cycle by cycle. Exit 1 on failure.
using System;
using Ts3Fixes;

static class StandWaitLaneTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static void Shape()
    {
        Check(StandWaitLaneCore.Applies(true, 0, false, true), "portal locked, no door locked, no answer, a door: the shape");
        Check(!StandWaitLaneCore.Applies(true, 1, false, true), "a door the plan locked (player lock, door rule): EA's wait");
        Check(!StandWaitLaneCore.Applies(true, 0, true, true), "a locked callback answer in the wait (privacy, mod): EA's wait");
        Check(!StandWaitLaneCore.Applies(true, 0, false, false), "nearest portal not a door (stairs, ladder): other rules");
        Check(!StandWaitLaneCore.Applies(false, 0, false, true), "another plan answer: not ours");
    }

    static void Holders()
    {
        Check(StandWaitLaneCore.Holder(true, false, false, false) == StandWaitLaneCore.kSelf, "the waiter itself");
        Check(StandWaitLaneCore.Holder(false, false, false, true) == StandWaitLaneCore.kPrivacy, "a privacy situation's Sim is never asked");
        Check(StandWaitLaneCore.Holder(false, true, true, true) == StandWaitLaneCore.kPrivacy, "privacy first");
        Check(StandWaitLaneCore.Holder(false, false, true, false) == StandWaitLaneCore.kPlayerOrder, "a Sim on a player's order is never asked");
        Check(StandWaitLaneCore.Holder(false, true, false, false) == StandWaitLaneCore.kWalking, "a Sim walking through is not asked");
        Check(StandWaitLaneCore.Holder(false, false, false, false) == StandWaitLaneCore.kTake, "an idle or waiting Sim is taken");
        Check(StandWaitLaneCore.kHolderNames.Length == 5, "a name per holder answer");
    }

    static StandWaitCore.Blocker Holder(ulong id, int rank, bool lane, bool waiting, bool namedMe)
    {
        StandWaitCore.Blocker b = new StandWaitCore.Blocker();
        b.Id = id; b.Rank = rank; b.Pushable = true; b.InScope = true; b.Partner = true; b.Lane = lane; b.Waiting = waiting; b.NamedMe = namedMe;
        return b;
    }

    // Collins: Rosemarie (id 1) and Cristobel (id 2), social partners, each on the other's lane end; plans fail with blocker
    // None. Without the rule neither is named (n = 0): no push, both wait to the timeout. With it each names the other.
    static void Collins()
    {
        int rank = StandWaitCore.Rank(1, false);
        bool[] push = new bool[1];
        StandWaitCore.Blocker[] none = new StandWaitCore.Blocker[0];
        StandWaitCore.Decision off = StandWaitCore.Decide(false, false, rank, 1, none, 0, new bool[0]);
        Check(off.Pushes == 0 && !off.Yield, "before: nobody named, nothing pushed (the 22 sim-min wait)");

        // the first cycle in which they name each other, neither has yet named the other in a past cycle, so both may push once
        // cycle 2+: mutual, equal rank: only the outranked Sim is pushed
        StandWaitCore.Blocker[] b = { Holder(2, rank, true, true, true) };
        StandWaitCore.Decision a = StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        bool aPushes = push[0];
        b[0] = Holder(1, rank, true, true, true);
        StandWaitCore.Decision c = StandWaitCore.Decide(false, false, rank, 2, b, 1, push);
        bool cPushes = push[0];
        Check(aPushes != cPushes && a.Withheld + c.Withheld == 1, "mutual: exactly one of the pair pushes, the other is withheld");
        Check(aPushes && !cPushes, "the lower object id outranks at equal rank: Rosemarie pushes Cristobel");
        StandWaitCore.Decision y = StandWaitCore.Decide(true, false, rank, 2, b, 1, push);
        Check(y.Yield && !y.YieldTerminate, "the pushed Sim yields with the game's push exit (the route goes on after the step aside)");

        b[0] = Holder(2, rank, true, false, false);
        StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        Check(push[0], "an idle Sim on the lane end (not waiting) is pushed, as the door does");
        b[0] = Holder(2, rank, false, false, false);
        StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        Check(!push[0], "a partner that is not on a lane end is spared as before");
        b[0] = Holder(2, rank, true, false, false); b[0].InScope = false;
        StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        Check(!push[0], "a household holder without standwaitlanehh is out of scope");
        b[0] = Holder(2, rank, true, false, false); b[0].Pushable = false;
        StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        Check(!push[0], "the game's IsSimPushable refusal holds");
        b[0] = Holder(2, StandWaitCore.Rank(3, false), true, true, true);
        StandWaitCore.Decide(false, false, rank, 1, b, 1, push);
        Check(!push[0], "mutual with a higher-priority holder: the waiter yields instead");
    }

    static int Main()
    {
        Shape();
        Holders();
        Collins();
        Console.WriteLine(sFails == 0 ? "standwaitlane self-check: PASS" : "standwaitlane self-check: " + sFails + " FAIL");
        return sFails == 0 ? 0 : 1;
    }
}
