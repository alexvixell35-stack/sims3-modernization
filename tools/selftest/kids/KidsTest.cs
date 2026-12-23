using System;
using Ts3Fixes;

// Offline self-check of the docs/939 rules: penwait / penwaithh (PenWaitCore) and objfailmemohh (ObjFailMemoCore.HhCounts
// with HhSharedCore.Scope as ObjFailMemo.cs calls it).
static class KidsTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // ---- PenWaitCore.Step: EA's condition first, the owner test only while EA would still wait
        long m = -1;
        Check(PenWaitCore.Step(false, false, 0, 10, ref m) == PenWaitCore.kDone && m == -1, "field cleared: done as EA, even with the owner gone");
        Check(PenWaitCore.Step(false, true, 0, 10, ref m) == PenWaitCore.kDone, "field cleared, owner running: done");
        for (long t = 0; t < 100000; t += 997) { m = -1; Check(PenWaitCore.Step(true, true, t, 10, ref m) == PenWaitCore.kWait, "owner runs: waits as long as EA (t " + t + ")"); }
        m = -1;
        Check(PenWaitCore.Step(true, false, 100, 10, ref m) == PenWaitCore.kWait && m == 100, "owner first seen missing: grace starts");
        Check(PenWaitCore.Step(true, false, 105, 10, ref m) == PenWaitCore.kWait, "owner missing within the grace: still waits");
        Check(PenWaitCore.Step(true, true, 107, 10, ref m) == PenWaitCore.kWait && m == -1, "owner back (a short transition): grace reset");
        Check(PenWaitCore.Step(true, false, 108, 10, ref m) == PenWaitCore.kWait && m == 108, "missing again: grace restarts");
        Check(PenWaitCore.Step(true, false, 117, 10, ref m) == PenWaitCore.kWait, "one tick short of the grace: waits");
        Check(PenWaitCore.Step(true, false, 118, 10, ref m) == PenWaitCore.kOwnerGone, "owner gone for the whole grace: wait ends");
        m = -1;
        Check(PenWaitCore.Step(true, false, 5, 0, ref m) == PenWaitCore.kOwnerGone, "zero grace: ends at once");
        // stuck state EA never leaves: field held, owner gone, any number of passes -> the fix always ends
        m = -1; bool ended = false;
        for (long t = 0; t < 1000 && !ended; t++) ended = PenWaitCore.Step(true, false, t, 60, ref m) == PenWaitCore.kOwnerGone;
        Check(ended, "stale field with the owner gone always ends (EA: never)");

        // the field clears mid-grace: a later hold with the owner gone starts a fresh grace (mutation review 2026-12-10)
        m = -1;
        PenWaitCore.Step(true, false, 200, 10, ref m);
        Check(PenWaitCore.Step(false, false, 205, 10, ref m) == PenWaitCore.kDone && m == -1, "field cleared mid-grace: grace reset");
        Check(PenWaitCore.Step(true, false, 215, 10, ref m) == PenWaitCore.kWait && m == 215, "held again later: a fresh grace, not the old one");

        // ---- walker take-out loop
        Check(!PenWaitCore.SpinYield(1) && !PenWaitCore.SpinYield(PenWaitCore.kSpinPasses), "EA's first passes unchanged (no yield)");
        Check(PenWaitCore.SpinYield(PenWaitCore.kSpinPasses + 1), "later passes yield");
        Check(!PenWaitCore.SpinCap(PenWaitCore.kSpinPasses, 1000000, 10), "no cap inside EA's passes");
        Check(!PenWaitCore.SpinCap(PenWaitCore.kSpinPasses + 5, 9, 10) && PenWaitCore.SpinCap(PenWaitCore.kSpinPasses + 5, 10, 10), "cap after the EA passes");
        Check(!PenWaitCore.SpinCap(PenWaitCore.kSpinPasses + 5, 1000000, 0), "zero cap: never");

        // ---- PlaySocial owner
        Check(PenWaitCore.SocialOwnerRuns(true, true, false, false), "registered master still current: runs");
        Check(!PenWaitCore.SocialOwnerRuns(true, false, true, false), "registered master no longer current (reset): gone");
        Check(PenWaitCore.SocialOwnerRuns(false, false, true, false), "unregistered (switch was off): playmate in PlaySocial, not waiting = master");
        Check(!PenWaitCore.SocialOwnerRuns(false, false, true, true), "both toddlers in the slave wait (stale flag): nobody runs the loop");
        Check(!PenWaitCore.SocialOwnerRuns(false, false, false, false), "playmate in another interaction: gone");

        // ---- objfailmemohh
        const int NoDest = ObjFailMemoCore.kNoDestination, NoPath = ObjFailMemoCore.kNoPath, Locked = ObjFailMemoCore.kPortalLocked;
        Check(ObjFailMemoCore.HhCounts(NoPath, true), "household: no path, no blocker counts");
        Check(!ObjFailMemoCore.HhCounts(NoPath, false), "household: no path with a blocker (Sim, object, wall) does not count");
        Check(!ObjFailMemoCore.HhCounts(NoDest, true), "household: no destination (slot in use) does not count");
        Check(!ObjFailMemoCore.HhCounts(Locked, true), "household: locked portal (privacy, player lock) does not count");
        Check(!ObjFailMemoCore.HhCounts(1, true) && !ObjFailMemoCore.HhCounts(3, true), "success / aborted never count");
        // scope as ObjFailMemo.cs: base switch = NPCs only, hh switch = household / selected only
        Check(HhSharedCore.Scope(true, true, true, true, false) != HhSharedCore.kGo, "objfailmemo alone never touches household Sims");
        Check(HhSharedCore.Scope(true, true, true, false, true) == HhSharedCore.kGo, "objfailmemohh covers household Sims");
        Check(HhSharedCore.Scope(true, true, false, false, true) != HhSharedCore.kGo, "objfailmemohh alone leaves NPCs to objfailmemo");
        Check(HhSharedCore.Scope(true, true, false, true, false) == HhSharedCore.kGo, "objfailmemo keeps its NPC scope");
        // memo with the hh path: one Sim, k=2 structural fails of separate attempts block; autonomy only is refused
        ObjFailMemoCore memo = new ObjFailMemoCore();
        int f;
        Check(memo.Record(5, 77, false, NoPath, 1, 100, 2000, 1000, 2, out f) == ObjFailMemoCore.kCounted, "hh fail 1 counted");
        Check(memo.Record(5, 77, false, NoPath, 2, 200, 2000, 1000, 2, out f) == ObjFailMemoCore.kBlocked, "hh fail 2 blocks");
        Check(memo.Test(5, 77, true, false, 300) == ObjFailMemoCore.kRefuse, "autonomous search refused");
        Check(memo.Test(5, 77, false, false, 300) == ObjFailMemoCore.kPass, "a non-autonomous search (player order) is never refused");
        Check(memo.Test(5, 77, true, false, 1300) == ObjFailMemoCore.kPass, "block ends after its hours");

        // ---- flagwait (FlagWaitCore): EA's end first, owner exit after the grace, cap from the first held pass
        long fm = -1, fh = -1;
        Check(FlagWaitCore.Step(false, true, false, 0, 10, 100, ref fm, ref fh) == FlagWaitCore.kDone && fh == -1, "field not held: done, nothing counted");
        Check(FlagWaitCore.Step(true, true, true, 5, 10, 100, ref fm, ref fh) == FlagWaitCore.kWait && fh == 5, "held, owner runs: waits, clock starts");
        Check(FlagWaitCore.Step(true, true, true, 104, 10, 100, ref fm, ref fh) == FlagWaitCore.kWait, "owner runs, cap one tick away: waits");
        Check(FlagWaitCore.Step(true, true, true, 105, 10, 100, ref fm, ref fh) == FlagWaitCore.kCap, "owner runs but the field held for the cap: released");
        fm = -1; fh = -1;
        Check(FlagWaitCore.Step(true, true, false, 0, 10, 0, ref fm, ref fh) == FlagWaitCore.kWait, "owner gone: grace starts");
        Check(FlagWaitCore.Step(true, true, false, 9, 10, 0, ref fm, ref fh) == FlagWaitCore.kWait, "within the grace: waits");
        Check(FlagWaitCore.Step(true, true, false, 10, 10, 0, ref fm, ref fh) == FlagWaitCore.kOwnerGone, "owner gone for the grace: released");
        fm = -1; fh = -1;
        Check(FlagWaitCore.Step(true, false, false, 0, 10, 50, ref fm, ref fh) == FlagWaitCore.kWait && FlagWaitCore.Step(true, false, false, 49, 10, 50, ref fm, ref fh) == FlagWaitCore.kWait, "no owner test (animation event, alarm callback): the owner never counts as gone");
        Check(FlagWaitCore.Step(true, false, false, 50, 10, 50, ref fm, ref fh) == FlagWaitCore.kCap, "no owner test: cap only");
        Check(FlagWaitCore.Step(false, false, false, 51, 10, 50, ref fm, ref fh) == FlagWaitCore.kDone && fh == -1 && fm == -1, "field flips (EA's normal end): clocks reset");
        Check(FlagWaitCore.Step(true, false, false, 60, 10, 50, ref fm, ref fh) == FlagWaitCore.kWait, "held again later: a fresh cap");
        fm = -1; fh = -1;
        FlagWaitCore.Step(true, true, false, 300, 10, 0, ref fm, ref fh);
        Check(FlagWaitCore.Step(false, true, false, 305, 10, 0, ref fm, ref fh) == FlagWaitCore.kDone && fm == -1, "field flips mid-grace: owner clock reset");
        Check(FlagWaitCore.Step(true, true, false, 315, 10, 0, ref fm, ref fh) == FlagWaitCore.kWait, "held again with the owner gone: a fresh grace");
        fm = -1; fh = -1;
        for (long t = 0; t < 100000; t += 777) Check(FlagWaitCore.Step(true, true, true, t, 10, 0, ref fm, ref fh) == FlagWaitCore.kWait, "owner runs, no cap: waits as long as EA (t " + t + ")");
        Check(FlagWaitCore.PingPongWaiter(true, false), "ping pong B (has a master, not it) is the waiter");
        Check(!FlagWaitCore.PingPongWaiter(true, true) && !FlagWaitCore.PingPongWaiter(false, false), "person A, or B before its master is known: not watched");

        // ---- flagwait watcher flag at world quit (Duet PR #3): a killed task never clears it, Quit must
        // mutant: Quit without Running = false: the next world never starts a watcher
        // mutant: Quit without Gen++: an old task's End clears the new task's flag
        // mutant: End without the generation test: same
        // mutant: Start returns true while Running: two watchers
        var fw = new FlagWaitCore.Watcher(); int g1, g2, g3;
        Check(fw.Start(out g1) && !fw.Start(out g2) && g1 == g2, "one watcher at a time");
        fw.Quit();  // the world quit killed task g1 without its finally
        Check(!fw.Running && !fw.Live(g1), "quit clears the start flag and retires the old task");
        Check(fw.Start(out g3) && g3 != g1, "next world: a new watcher starts");
        fw.End(g1);  // the old task did wake: its finally
        Check(fw.Running && fw.Live(g3), "an old task's end does not clear the new task's flag");
        fw.End(g3);
        Check(!fw.Running && fw.Start(out g3), "the live task's end clears the flag");

        if (sFails > 0) { Console.WriteLine("kids selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("kids selftest: ok");
    }
}
