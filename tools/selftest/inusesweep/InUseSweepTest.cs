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
        Check(InUseSweepCore.Decide(false, true, true, 99f, 30f, G) == Wt, "same head interaction as at the mark: wait (it may still release)");
        Check(InUseSweepCore.Decide(false, true, false, 29.9f, 30f, G) == Wt, "too young a mark: wait");
        Check(InUseSweepCore.Decide(false, true, false, float.NaN, 30f, G) == Wt && InUseSweepCore.Decide(false, true, false, -5f, 30f, G) == Wt, "clock NaN / went back: wait");
        Check(InUseSweepCore.Decide(false, true, false, 30f, 30f, G) == R, "orphaned, old enough, other head: released");
        Check(InUseSweepCore.Decide(false, true, false, 30f, 30f, W) == InUseSweepCore.kWould, "switch off: would");
        Check(InUseSweepCore.Decide(false, true, false, 30f, 30f, X) == InUseSweepCore.kExempt, "out of scope: exempt");
        // head identity
        Check(!InUseSweepCore.SameHead(0, 0), "two idle heads are not the same interaction");
        Check(InUseSweepCore.SameHead(7, 7) && !InUseSweepCore.SameHead(7, 8) && !InUseSweepCore.SameHead(7, 0), "head ids");
        Check(InUseSweepCore.MinMinutes(30f) == 30f && InUseSweepCore.MinMinutes(0f) == 1f && InUseSweepCore.MinMinutes(float.NaN) == 1f && InUseSweepCore.MinMinutes(-3f) == 1f, "min minutes floor");
        // scope through the shared rule
        Check(HhSharedCore.Scope(true, true, false, true, false) == G && HhSharedCore.Scope(true, true, true, true, false) == X, "npc on, household needs hh");
        Check(HhSharedCore.Scope(true, true, true, false, true) == G && HhSharedCore.Scope(true, false, false, true, true) == X, "hh alone covers household; toddlers never");
        // marks
        InUseSweepCore.Marks m = new InUseSweepCore.Marks();
        InUseSweepCore.Marks.Mark old;
        m.BeginPass();
        Check(!m.Seen(1, 2, InUseSweepCore.kUseList, 5, 10f, out old), "new mark");
        Check(!m.Seen(1, 2, InUseSweepCore.kPart, 5, 10f, out old), "part kind is its own mark");
        Check(!m.Seen(3, 2, InUseSweepCore.kUseList, 5, 10f, out old) && m.Count == 3, "three marks");
        Check(m.Sweep() == 0, "nothing dropped inside its own pass");
        m.BeginPass();
        Check(m.Seen(1, 2, InUseSweepCore.kUseList, 9, 50f, out old) && old.Head == 5 && old.At == 10f, "second sighting keeps the first mark");
        m.Forget(1, 2, InUseSweepCore.kPart);
        Check(m.Sweep() == 1 && m.Count == 1, "unseen marks dropped at the end of a pass");
        m.BeginPass();
        Check(m.Sweep() == 1 && m.Count == 0, "a hold no longer orphaned loses its mark");
        InUseSweepCore.Marks cap = new InUseSweepCore.Marks(); cap.Cap = 4; cap.BeginPass();
        for (ulong i = 0; i < 9; i++) cap.Seen(i, 1, 0, 0, 0f, out old);
        Check(cap.Count <= 4 && cap.Overflows == 2 && cap.High == 4, "capped: cleared on overflow");
        Console.WriteLine((sFail == 0 ? "OK" : "FAILED") + " inusesweep selftest: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
