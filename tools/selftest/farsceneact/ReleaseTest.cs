using Ts3Fixes;
using A = Ts3Fixes.FarSceneActCore;

// Rodney's three conditions for the non-autonomous dance floor push (PR #3 comment 7861463747): the push shape (autonomy
// priority, cancellable, not must-run; only the instance's own autonomous flag false), and the release after the dance (the watch,
// the next head, no re-push inside the cool-down)
static partial class FarSceneActTest
{
    static partial void ReleaseCases()
    {
        int dance = A.Find("ln-dancefloor"), fish = A.Find("fishing");
        // 1-2: the dance floor instance is made cancellable at autonomy priority; a high or user priority, a non-cancellable or a
        // must-run instance is never pushed; autonomous rows are as before (not read back)
        Eq("dance instance own flag only: non-autonomous", false, A.kRows[dance].Auto);
        Eq("every push cancellable by the player", true, A.kPushCancellable);
        Eq("dance shape as made", true, A.ShapeOk(A.kRows[dance].Auto, true, A.kPushCancellable, false));
        Eq("dance above autonomy priority", false, A.ShapeOk(A.kRows[dance].Auto, false, true, false));
        Eq("dance not cancellable", false, A.ShapeOk(A.kRows[dance].Auto, true, false, false));
        Eq("dance must-run", false, A.ShapeOk(A.kRows[dance].Auto, true, true, true));
        Eq("autonomous row not read back", true, A.ShapeOk(A.kRows[fish].Auto, false, false, true));
        foreach (A.Row x in A.kRows) if (!x.Auto) Eq(x.Name + " shape as made", true, A.ShapeOk(x.Auto, true, A.kPushCancellable, false));

        // 3: the watch. Running: wait (at most kRunMax checks); out of the queue: the end; after: the next head, at most kNextMax
        Eq("running", A.EWait, A.Watch(A.WRun, 1, false, true, true));
        Eq("running, a head that is not ours yet does not end it", A.EWait, A.Watch(A.WRun, 5, false, true, true));
        Eq("left the queue", A.EEnd, A.Watch(A.WRun, 3, false, false, false));
        Eq("left the queue with a next head", A.EEnd, A.Watch(A.WRun, 3, false, false, true));
        Eq("run maximum", A.EMax, A.Watch(A.WRun, A.kRunMax, false, true, false));
        Eq("run below maximum", A.EWait, A.Watch(A.WRun, A.kRunMax - 1, false, true, false));
        Eq("after: waiting", A.EWait, A.Watch(A.WAfter, 1, false, false, false));
        Eq("after: next head", A.ENext, A.Watch(A.WAfter, 1, false, false, true));
        Eq("after: no next head in time", A.ENone, A.Watch(A.WAfter, A.kNextMax, false, false, false));
        Eq("after: below the next maximum", A.EWait, A.Watch(A.WAfter, A.kNextMax - 1, false, false, false));
        Eq("gone", A.EGone, A.Watch(A.WRun, 1, true, true, false));
        Eq("gone after", A.EGone, A.Watch(A.WAfter, 1, true, false, true));
        Eq("next wait is bounded (about a Sim hour)", true, A.kNextMax > 0 && A.kNextMax <= 120);

        // released: neither F2's hide nor a row record holds the Sim
        Eq("released", true, A.Released(false, false));
        Eq("still hidden by F2", false, A.Released(true, false));
        Eq("still a row record", false, A.Released(false, true));

        // the next head: autonomy, a push by EA or the player, the same row again
        Eq("next by autonomy", A.NAuto, A.Next(true, false));
        Eq("next pushed", A.NOther, A.Next(false, false));
        Eq("next the same row", A.NSame, A.Next(false, true));
        Eq("next the same row, autonomous", A.NSame, A.Next(true, true));

        // counts: end, outcome
        A c = new A();
        c.End(false, false); c.End(true, false); c.End(false, true);
        Eq("ended", 2L, c.D[A.DEnded]);
        Eq("cancelled", 1L, c.D[A.DCancelled]);
        Eq("ended hidden", 1L, c.D[A.DHidden]);
        c.Outcome(A.ENext, A.NAuto); c.Outcome(A.ENext, A.NOther); c.Outcome(A.ENext, A.NSame); c.Outcome(A.ENone, -1); c.Outcome(A.EMax, -1); c.Outcome(A.EGone, -1);
        Eq("next auto", 1L, c.D[A.DNextAuto]);
        Eq("next other", 1L, c.D[A.DNextOther]);
        Eq("next same", 1L, c.D[A.DNextSame]);
        Eq("next none", 1L, c.D[A.DNextNone]);
        Eq("watch max", 1L, c.D[A.DMax]);
        Eq("D names", A.kD, A.kDName.Length);

        // the harness verdict: an end, an autonomous next head, never the same row, never none
        Eq("released ok", true, A.ReleasedOk(1, 1, 0, 0));
        Eq("released: no dance ended", false, A.ReleasedOk(0, 1, 0, 0));
        Eq("released: no autonomous next", false, A.ReleasedOk(1, 0, 0, 0));
        Eq("released: the same row again", false, A.ReleasedOk(2, 1, 1, 0));
        Eq("released: no next head", false, A.ReleasedOk(2, 1, 0, 1));

        // no re-push inside the cool-down: the same Sim and row held for kCoolUs, other Sims, other rows and autonomous rows free
        A k = new A();
        long t0 = 1000L * 1000000;
        k.CoolNote(7UL, dance, t0);
        Eq("cool: same Sim and row at once", true, k.Cooling(7UL, dance, t0));
        Eq("cool: inside the cool-down", true, k.Cooling(7UL, dance, t0 + A.kCoolUs - 1));
        Eq("cool: after the cool-down", false, k.Cooling(7UL, dance, t0 + A.kCoolUs));
        Eq("cool: a clock that went back", false, k.Cooling(7UL, dance, t0 - 1));
        Eq("cool: another Sim", false, k.Cooling(8UL, dance, t0 + 1));
        k.CoolNote(7UL, fish, t0);
        Eq("cool: autonomous rows never held", false, k.Cooling(7UL, fish, t0 + 1));
        Eq("cool: autonomous rows not noted", 1, k.CoolCount);
        Eq("cool: at least half an hour", true, A.kCoolUs >= 1800L * 1000000);
        for (ulong id = 100; id < 100 + (ulong)A.kCoolMax + 5; id++) k.CoolNote(id, dance, t0);
        Eq("cool: capped", A.kCoolMax, k.CoolCount);
        Eq("cool: oldest dropped", false, k.Cooling(7UL, dance, t0 + 1));
        Eq("cool: newest kept", true, k.Cooling(100UL + (ulong)A.kCoolMax + 4, dance, t0 + 1));
        k.CoolNote(100UL + (ulong)A.kCoolMax + 4, dance, t0 + 5);
        Eq("cool: a note again replaces", A.kCoolMax, k.CoolCount);
        k.Clear();
        Eq("cool: cleared", 0, k.CoolCount);
    }
}
