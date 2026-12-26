using System;
using Ts3Fixes;

// Offline checks of InUseSweepCore (inusesweep, docs/961).
static class InUseSweepTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int G = HhSharedCore.kGo, W = HhSharedCore.kWould, X = HhSharedCore.kExempt;
        const int K = InUseSweepCore.kKeep, M = InUseSweepCore.kMark, Wt = InUseSweepCore.kWait, R = InUseSweepCore.kRelease;
        // decision table
        Check(InUseSweepCore.Decide(true, true, false, 99f, 30f, G) == K, "busy: kept whatever was marked");
        Check(InUseSweepCore.Decide(false, false, false, float.NaN, 30f, G) == M, "first orphaned sighting: marked only");
        Check(InUseSweepCore.Decide(false, true, true, 99f, 30f, G) == Wt, "the Sim has an interaction: wait (it may be using the hold, a guarded add leaves no trace)");
        Check(InUseSweepCore.Decide(false, true, false, 29.9f, 30f, G) == Wt, "too young a mark: wait");
        Check(InUseSweepCore.Decide(false, true, false, float.NaN, 30f, G) == Wt && InUseSweepCore.Decide(false, true, false, -5f, 30f, G) == Wt, "clock NaN / went back: wait");
        Check(InUseSweepCore.Decide(false, true, false, 30f, 30f, G) == R, "orphaned, old enough, no interaction: released");
        Check(InUseSweepCore.Decide(false, true, false, 30f, 30f, W) == InUseSweepCore.kWould, "switch off: would");
        Check(InUseSweepCore.Decide(false, true, false, 30f, 30f, X) == InUseSweepCore.kExempt, "out of scope: exempt");
        // same object taken again between two passes (the use list changed)
        Check(InUseSweepCore.Decide(false, true, false, 30f, 30f, G, true) == M, "list changed: marked anew");
        Check(InUseSweepCore.Decide(false, true, true, 30f, 30f, G, true) == Wt, "list changed while the Sim acts: wait");
        Check(InUseSweepCore.Retaken(3, 4) && !InUseSweepCore.Retaken(3, 3), "version changed / unchanged");
        Check(InUseSweepCore.Retaken(-1, -1) && InUseSweepCore.Retaken(3, -1), "unreadable version: never released");
        // deliberate hold without an interaction on the object
        Check(InUseSweepCore.SkipType("BonehildaCoffin") && !InUseSweepCore.SkipType("Stove"), "Bonehilda's coffin keeps her listed: skipped");
        Check(InUseSweepCore.MinMinutes(30f) == 30f && InUseSweepCore.MinMinutes(0f) == 1f && InUseSweepCore.MinMinutes(float.NaN) == 1f && InUseSweepCore.MinMinutes(-3f) == 1f, "min minutes floor");
        // scope through the shared rule
        Check(HhSharedCore.Scope(true, true, false, true, false) == G && HhSharedCore.Scope(true, true, true, true, false) == X, "npc on, household needs hh");
        Check(HhSharedCore.Scope(true, true, true, false, true) == G && HhSharedCore.Scope(true, false, false, true, true) == X, "hh alone covers household; toddlers never");
        // marks
        InUseSweepCore.Marks m = new InUseSweepCore.Marks();
        InUseSweepCore.Marks.Mark old;
        m.BeginPass();
        Check(!m.Seen(1, 2, InUseSweepCore.kUseList, 10f, out old), "new mark");
        Check(!m.Seen(1, 2, InUseSweepCore.kPart, 10f, out old), "part kind is its own mark");
        Check(!m.Seen(3, 2, InUseSweepCore.kUseList, 10f, out old) && m.Count == 3, "three marks");
        Check(m.Sweep() == 0, "nothing dropped inside its own pass");
        m.Seen(8, 8, 0, 0f, out old, 42); m.Seen(8, 8, 0, 1f, out old, 43);
        Check(old.Ver == 42, "the mark keeps the version of the first sighting");
        m.Forget(8, 8, 0);
        m.BeginPass();
        Check(m.Seen(1, 2, InUseSweepCore.kUseList, 50f, out old) && old.At == 10f, "second sighting keeps the first mark");
        m.Forget(1, 2, InUseSweepCore.kPart);
        Check(m.Sweep() == 1 && m.Count == 1, "unseen marks dropped at the end of a pass");
        m.BeginPass();
        Check(m.Sweep() == 1 && m.Count == 0, "a hold no longer orphaned loses its mark");
        InUseSweepCore.Marks cap = new InUseSweepCore.Marks(); cap.Cap = 4; cap.BeginPass();
        for (ulong i = 0; i < 9; i++) cap.Seen(i, 1, 0, 0f, out old);
        Check(cap.Count <= 4 && cap.Overflows == 2 && cap.High == 4, "capped: cleared on overflow");
        // direct fixes (docs/961 §7)
        Check(InUseDirectCore.Chair(true, false, G) == R && InUseDirectCore.Chair(true, true, G) == K && InUseDirectCore.Chair(false, false, G) == K, "siteatchair: orphaned chair released; seated or not listed kept");
        Check(InUseDirectCore.Chair(true, false, W) == InUseSweepCore.kWould && InUseDirectCore.Chair(true, false, X) == InUseSweepCore.kExempt, "siteatchair: off would, household exempt");
        Check(InUseDirectCore.Seat(true, false, G) == R && InUseDirectCore.Seat(true, true, G) == K && InUseDirectCore.Seat(false, false, G) == K, "napseat: the other seat cleared, the Sim's own seat kept");
        Check(InUseDirectCore.Seat(true, false, W) == InUseSweepCore.kWould, "napseat: off would");
        Check(InUseDirectCore.Tile(true, false, G) == R && InUseDirectCore.Tile(true, true, G) == K && InUseDirectCore.Tile(false, false, G) == K, "tileguard: orphaned tile destroyed; held or gone kept");
        Check(InUseDirectCore.Tile(true, false, X) == InUseSweepCore.kExempt, "tileguard: household walk exempt without hh");
        Check(InUseDirectCore.TileHeld(true, false, false) && InUseDirectCore.TileHeld(false, true, false) && InUseDirectCore.TileHeld(false, false, true) && !InUseDirectCore.TileHeld(false, false, false), "tileguard (#918 review): a tile the keep, a queued teleport or any other field of the owner holds is not destroyed");
        Check(InUseDirectCore.Stranded(0, 1) && !InUseDirectCore.Stranded(2, 1) && !InUseDirectCore.Stranded(0, 0), "resetcleanuplog: stranded only with an empty queue and pending interactions");
        Console.WriteLine((sFail == 0 ? "OK" : "FAILED") + " inusesweep selftest: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
