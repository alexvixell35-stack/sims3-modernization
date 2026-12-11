using System;
using Ts3Fixes;

// Offline self-check of StrandRefailCore (strandrefail).
static class StrandRefailTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    const int NoPath = StrandRefailCore.kNoPath, Strand = StrandRefailCore.kStrand, Counted = StrandRefailCore.kCounted;
    const int Grace = StrandRefailCore.kGraceMs;

    static int F(StrandRefailCore m, ulong s, int res, float sx, float gx, int now) { return m.Note(s, false, res, sx, 0f, 0f, gx, 0f, 100f, now); }

    static void Main()
    {
        StrandRefailCore m = new StrandRefailCore();
        // three goals 8+ m apart, one spot, after the grace = strand
        Check(F(m, 1, NoPath, 0f, 0f, 0) == Counted, "first failure counted");
        Check(F(m, 1, NoPath, 0f, 20f, 100) == Counted, "second goal counted");
        Check(F(m, 1, NoPath, 0f, 40f, Grace) == Strand, "third goal after the grace: strand");
        m.Clear();
        // before the grace: no verdict, then the next failure after it gives one
        F(m, 1, NoPath, 0f, 0f, 0); F(m, 1, NoPath, 0f, 20f, 10);
        Check(F(m, 1, NoPath, 0f, 40f, Grace - 1) == Counted, "inside the grace: no verdict");
        Check(F(m, 1, NoPath, 0f, 40f, Grace + 5) == Strand, "same goal again after the grace: strand");
        m.Clear();
        // the same goal (or one within 8 m) re-planned is one goal: that is a goal problem, not a stranded start
        F(m, 1, NoPath, 0f, 0f, 0); F(m, 1, NoPath, 0f, 3f, 10);
        Check(F(m, 1, NoPath, 0f, 6f, Grace + 10) == Counted, "goals within 8 m are one goal");
        m.Clear();
        // other failure kinds and successes
        Check(F(m, 1, 17, 0f, 0f, 0) == StrandRefailCore.kNone && m.Count == 0, "Sim blocker never counted");
        Check(F(m, 1, 10, 0f, 0f, 0) == StrandRefailCore.kNone && m.Count == 0, "no destination never counted");
        F(m, 1, NoPath, 0f, 0f, 0); F(m, 1, NoPath, 0f, 20f, 10);
        Check(m.Note(1, true, 1, 0f, 0f, 0f, 20f, 0f, 0f, 20) == StrandRefailCore.kCleared && m.Count == 0, "success 20 m out clears");
        Check(F(m, 1, NoPath, 0f, 40f, Grace + 30) == Counted, "after a success the streak starts over");
        Check(m.Note(2, true, 1, 0f, 0f, 0f, 20f, 0f, 0f, 20) == StrandRefailCore.kNone && m.Count == 1, "success with no row: nothing");
        m.Clear();
        // EA's route-failure follow-up (SimRoutingComponent.DoRouteFailureBehavior): a turn in place (goal = his spot) and a walk
        // to the blocker's 1-3 m ring succeed inside the trap; neither ends the streak (strandr1210d/e: 8846 cleared it 5 times)
        F(m, 1, NoPath, 0f, 0f, 0);
        Check(m.Note(1, true, 1, 0f, 0f, 0f, 0f, 0f, 0f, 5) == StrandRefailCore.kNone && m.Count == 1, "turn in place keeps the streak");
        Check(m.Note(1, true, 1, 0f, 0f, 0f, 2f, 0f, 2f, 6) == StrandRefailCore.kNone && m.Count == 1, "walk to the blocker ring keeps the streak");
        Check(F(m, 1, NoPath, 1.5f, 20f, 10) == Counted, "a failure 1.5 m from the start (after the walk) continues the streak");
        Check(F(m, 1, NoPath, 2f, 40f, Grace) == Strand, "Go Here orders + follow-ups from a 3x3 box: strand");
        m.Clear();
        F(m, 1, NoPath, 0f, 0f, 0);
        Check(m.Note(1, true, 1, 0f, 0f, 0f, 7.9f, 0f, 0f, 5) == StrandRefailCore.kNone, "success 7.9 m out keeps the streak");
        Check(m.Note(1, true, 1, 0f, 0f, 0f, 0f, 0f, 8.1f, 6) == StrandRefailCore.kCleared, "success 8.1 m out clears");
        m.Clear();
        // strandr1211c: the follow-up's own plan fails NoPath to the box counter 2 m away; it is no goal, and the verdict falls on
        // the next real order (a far goal UfTeleport can take), never on the follow-up
        Check(m.Note(1, false, NoPath, 0f, 0f, 0f, 2f, 0f, 0f, 0) == StrandRefailCore.kNone && m.Count == 0, "failure to a goal 2 m away: no row");
        F(m, 1, NoPath, 0f, 0f, 0);
        Check(m.Note(1, false, NoPath, 0f, 0f, 0f, 2f, 0f, 1f, 5) == StrandRefailCore.kNone, "follow-up to the counter: not a goal");
        Check(F(m, 1, NoPath, 0f, 20f, 3000) == Counted, "second order: goal 2");
        Check(m.Note(1, false, NoPath, 0f, 0f, 0f, -2f, 0f, 0f, 3001) == StrandRefailCore.kNone, "its follow-up: no verdict on it");
        Check(F(m, 1, NoPath, 0f, 40f, 6000) == Strand, "third order: verdict on a far goal");
        m.Clear();
        Check(m.Note(1, false, NoPath, 0f, 0f, 0f, 7.9f, 0f, 0f, 0) == StrandRefailCore.kNone && m.Count == 0, "goal 7.9 m away: not counted");
        Check(m.Note(1, false, NoPath, 0f, 0f, 0f, 8.1f, 0f, 0f, 0) == Counted, "goal 8.1 m away: counted");
        m.Clear();
        // the Sim moved: a new streak at the new spot
        F(m, 1, NoPath, 0f, 0f, 0); F(m, 1, NoPath, 0f, 20f, 10);
        Check(F(m, 1, NoPath, 4f, 40f, Grace + 10) == StrandRefailCore.kMoved, "moved 4 m: new streak");
        Check(F(m, 1, NoPath, 4f, 60f, Grace + 20) == Counted, "new streak needs its own goals");
        m.Clear();
        // the window: an old streak does not count
        F(m, 1, NoPath, 0f, 0f, 0); F(m, 1, NoPath, 0f, 20f, 10);
        Check(F(m, 1, NoPath, 0f, 40f, StrandRefailCore.kWindowMs + 11) == StrandRefailCore.kMoved, "past the window: new streak");
        m.Clear();
        // Sims are apart
        F(m, 1, NoPath, 0f, 0f, 0); F(m, 2, NoPath, 0f, 20f, 10);
        Check(F(m, 3, NoPath, 0f, 40f, Grace + 10) == Counted && m.Count == 3, "one row per Sim");
        Check(F(m, 1, NoPath, 0f, 20f, Grace + 10) == Counted, "Sim 1 has 2 goals only");
        m.Clear();
        // Forget drops the row: one verdict per streak
        F(m, 1, NoPath, 0f, 0f, 0); F(m, 1, NoPath, 0f, 20f, 10); F(m, 1, NoPath, 0f, 40f, Grace);
        m.Forget(1);
        Check(F(m, 1, NoPath, 0f, 60f, Grace + 1) == Counted, "after Forget a new streak");
        m.Clear();
        // bounded table
        for (ulong s = 1; s <= StrandRefailCore.kMax; s++) F(m, s, NoPath, 0f, 0f, 0);
        Check(m.Count == StrandRefailCore.kMax, "table fills to kMax");
        Check(F(m, 99999, NoPath, 0f, 0f, 1) == StrandRefailCore.kFull && m.Count == 0, "full table cleared");
        // wrap of TickCount
        m.Clear();
        F(m, 1, NoPath, 0f, 0f, int.MaxValue - 10); F(m, 1, NoPath, 0f, 20f, int.MaxValue - 5);
        Check(F(m, 1, NoPath, 0f, 40f, unchecked(int.MaxValue + Grace)) == Strand, "TickCount wrap");

        // seen arm: scope (UnseenFallbackCore why codes): seen NPCs only; never unseen, household / selected / unknown, held, goal-household, birth
        Check(StrandRefailCore.SeenScope(4) && StrandRefailCore.SeenScope(5) && StrandRefailCore.SeenScope(6) && StrandRefailCore.SeenScope(8), "why 4, 5, 6, 8 are seen scope");
        for (int w = -1; w <= 10; w++)
            if (w != 4 && w != 5 && w != 6 && w != 8) Check(!StrandRefailCore.SeenScope(w), "why " + w + " is not seen scope");
        // Kelvin Burnette (12-10): GoHome, Diner, VisitCommunityLot all NoPath from one room while seen (why 6): a verdict
        m.Clear();
        F(m, 7, NoPath, 0f, 0f, 0); F(m, 7, NoPath, 0f, 0f, 500); F(m, 7, NoPath, 0f, 30f, 1000);
        Check(F(m, 7, NoPath, 0f, 60f, Grace + 1000) == Strand, "seen townie: 3 goals from one room");
        // one table for both scopes: a streak begun seen and ended unseen is one streak
        m.Clear();
        F(m, 8, NoPath, 0f, 0f, 0); F(m, 8, NoPath, 0f, 20f, 10);
        Check(F(m, 8, NoPath, 0f, 40f, Grace) == Strand, "a streak across scopes");
        // MayArm: once per 180 sim-minutes per Sim (EA: 3 rounds of at most 60 sim-minutes)
        Check(StrandRefailCore.kArmHoldMin == 180, "hold = 3 x 60");
        Check(m.MayArm(7, 1000), "first arming");
        Check(!m.MayArm(7, 1000 + 179), "re-arm inside EA's chain refused");
        Check(m.MayArm(8, 1001), "another Sim arms");
        Check(m.MayArm(7, 1000 + 180), "re-arm after the chain");
        Check(m.MayArm(7, 10), "sim clock went back (new world): arms");
        // review 12-11 F4: the test alone stamps nothing (an arming that threw leaves no hold)
        Check(m.CanArm(9, 500) && m.CanArm(9, 501), "CanArm does not stamp");
        m.MarkArmed(9, 501);
        Check(!m.CanArm(9, 600) && m.CanArm(9, 501 + 180), "MarkArmed starts the hold");
        m.Clear();
        Check(m.ArmedCount == 0 && m.MayArm(7, 11), "Clear forgets armings");
        m.Clear();
        for (ulong s2 = 1; s2 <= StrandRefailCore.kMax; s2++) m.MayArm(s2, 0);
        Check(m.ArmedCount == StrandRefailCore.kMax, "arm table fills to kMax");
        Check(m.MayArm(99999, 1) && m.ArmedCount == 1, "full arm table cleared");

        if (sFails > 0) { Console.WriteLine("strandrefail selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("strandrefail selftest: ok");
    }
}
