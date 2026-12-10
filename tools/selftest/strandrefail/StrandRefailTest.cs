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
        Check(m.Note(1, true, 1, 0f, 0f, 0f, 0f, 0f, 0f, 20) == StrandRefailCore.kCleared && m.Count == 0, "success clears");
        Check(F(m, 1, NoPath, 0f, 40f, Grace + 30) == Counted, "after a success the streak starts over");
        m.Clear();
        // the Sim moved: a new streak at the new spot
        F(m, 1, NoPath, 0f, 0f, 0); F(m, 1, NoPath, 0f, 20f, 10);
        Check(F(m, 1, NoPath, 1f, 40f, Grace + 10) == StrandRefailCore.kMoved, "moved 1 m: new streak");
        Check(F(m, 1, NoPath, 1f, 60f, Grace + 20) == Counted, "new streak needs its own goals");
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

        if (sFails > 0) { Console.WriteLine("strandrefail selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("strandrefail selftest: ok");
    }
}
