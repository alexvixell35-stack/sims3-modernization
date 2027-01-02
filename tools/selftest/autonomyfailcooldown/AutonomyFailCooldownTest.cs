using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline self-check of mods/ts3fixes/src/AutonomyFailCooldownCore.cs: AfcRow against a list model of failure times, plus
// the failure and offer decisions.
static class AutonomyFailCooldownTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        const long W = 60, L = 120;

        // fixed cases
        AfcRow r = new AfcRow();
        Check(!r.Cooling(0, L), "new row is not cooling");
        Check(!r.Fail(0, W, L), "one failure starts nothing");
        Check(r.Fail(60, W, L), "second failure within the window (60 after the first) starts the cooldown");
        Check(r.Cooling(61, L) && r.Cooling(179, L) && !r.Cooling(180, L), "cooldown lasts len");
        Check(!r.Cooling(30, L), "clock went back: a cooldown ending more than len ahead does not refuse");
        Check(!r.Cooling(59, L), "clock went back 1 tick before the start: ends 121 ahead, not refused");
        Check(!r.Fail(200, W, L), "after a cooldown the count starts again");
        r.Ok();
        Check(!r.Cooling(70, L) && !r.Fail(210, W, L), "a good run clears the cooldown and the streak");
        r = new AfcRow();
        r.Fail(0, W, L);
        Check(!r.Fail(61, W, L), "first failure fell out of the window: no cooldown");
        Check(r.Fail(100, W, L), "61 and 100 are inside one window");

        // decisions
        Check(AfcRow.CountsAsRouteFailure(true, false, false, true, false), "autonomous, RouteFailed: counts");
        Check(AfcRow.CountsAsRouteFailure(true, false, false, false, true), "autonomous, last plan failed: counts");
        Check(!AfcRow.CountsAsRouteFailure(false, false, false, true, true), "player-queued never counts");
        Check(!AfcRow.CountsAsRouteFailure(true, true, false, true, true), "cancelled never counts");
        Check(!AfcRow.CountsAsRouteFailure(true, false, true, true, true), "a cancel reason (user, higher priority) never counts");
        Check(!AfcRow.CountsAsRouteFailure(true, false, false, false, false), "no failed route: not counted");
        Check(!AfcRow.CountsAsRouteFailure(true, false, false, true, true, true), "a locked door (privacy lock) in the last minutes: not counted");
        Check(AfcRow.CountsAsRouteFailure(true, false, false, true, false, false), "no recent lock: counts as before");
        Check(AfcRow.AutonomousOffer(true, false), "autonomy search: may refuse");
        Check(!AfcRow.AutonomousOffer(false, false) && !AfcRow.AutonomousOffer(true, true) && !AfcRow.AutonomousOffer(false, true),
            "pie menu (UserDirected) or a non-autonomous call: never refused");

        // which row a dequeued head counts on (continuations count on their autonomous pusher)
        Check(AfcRow.Row(true, true, false, true, false) == AfcRow.kWait, "MopBurntTiles succeeded with MopBurnt queued behind: wait, nothing cleared");
        Check(AfcRow.Row(false, true, true, false, true) == AfcRow.kPusher, "MopBurnt (Terrain) failed: counts on its pusher MopBurntTiles");
        Check(AfcRow.Row(true, true, true, false, true) == AfcRow.kPusher, "MopBurnt succeeded: clears its pusher's row");
        Check(AfcRow.Row(false, false, true, false, false) == AfcRow.kPusher, "a continuation without the Autonomous flag still counts on its autonomous pusher");
        Check(AfcRow.Row(true, true, true, true, false) == AfcRow.kWait, "a continuation that pushed another one: wait for the last");
        Check(AfcRow.Row(false, true, false, false, true) == AfcRow.kNone, "a Terrain target with no recorded pusher: not keyed");
        Check(AfcRow.Row(false, false, false, false, false) == AfcRow.kNone, "player-queued, no autonomous pusher: never keyed");
        Check(AfcRow.Row(false, true, false, true, false) == AfcRow.kOwn, "a failure never waits, even with a continuation queued");
        Check(AfcRow.Row(true, true, false, false, false) == AfcRow.kOwn, "a plain success clears its own row");
        // script pushes (Hidden): SwimAroundCallback's DoggySwimAround failures record nothing; successes still clear
        Check(!AfcRow.OwnRow(true, true, false), "a Hidden autonomous head that failed: no row (no scored offer to refuse)");
        Check(AfcRow.OwnRow(true, true, true), "a Hidden autonomous head that succeeded: still clears its row");
        Check(AfcRow.OwnRow(true, false, false) && AfcRow.OwnRow(true, false, true), "an autonomy pick (not Hidden): as before");
        Check(!AfcRow.OwnRow(false, false, false) && !AfcRow.OwnRow(false, true, true), "player-queued: never its own row");
        Check(AfcRow.Row(false, AfcRow.OwnRow(true, true, false), false, false, false) == AfcRow.kNone, "Hidden failure: kNone");
        Check(AfcRow.Row(false, AfcRow.OwnRow(false, true, false), true, false, false) == AfcRow.kPusher, "a Hidden continuation still counts on its autonomous pusher");
        // LookOutWindow: a run that reached the inside paws spot after EA rejected the outside one ends succeeded: clears, never counts
        Check(AfcRow.Row(true, AfcRow.OwnRow(true, false, true), false, false, false) == AfcRow.kOwn, "LookOutWindow succeeded after a failed side plan: clears");
        Check(!AfcRow.CountsAsRouteFailure(true, false, true, true, true), "LookOutWindow cancelled by HigherPriorityNext after a failed plan: not counted");
        // a MopBurntTiles -> MopBurnt chain: two failed MopBurnts within the window cool the pusher's row down
        r = new AfcRow();
        Check(!r.Fail(0, W, L) && r.Fail(40, W, L) && r.Cooling(41, L), "two failed continuations on one pusher row start the cooldown");

        // all targets (AfcDefRow): Roxy's LookOutWindow, 2 failures per window, the third window starts it
        AfcDefRow d = new AfcDefRow();
        Check(!d.Fail(1, 0, W, L) && !d.Fail(1, 10, W, L) && !d.Fail(2, 20, W, L) && !d.Fail(2, 30, W, L), "two windows, 2 failures each: nothing");
        Check(d.Fail(3, 40, W, L) && d.Cooling(41, L) && d.Cooling(159, L) && !d.Cooling(160, L), "third distinct window within W: all targets for len");
        Check(!d.Fail(4, 50, W, L) && !d.Fail(5, 51, W, L) && d.Fail(6, 52, W, L), "after it starts, counting starts over");
        d = new AfcDefRow();
        Check(!d.Fail(7, 0, W, L) && !d.Fail(7, 1, W, L) && !d.Fail(7, 2, W, L) && !d.Fail(7, 3, W, L), "one target failing again and again is the per-target row's case");
        d = new AfcDefRow();
        Check(!d.Fail(1, 0, W, L) && !d.Fail(2, 10, W, L) && !d.Fail(3, W + 5, W, L), "the first target fell out of the window");
        Check(d.Fail(4, W + 6, W, L), "then two in the window plus a new one");
        d = new AfcDefRow();
        Check(!d.Fail(1, 0, W, L) && !d.Fail(2, 1, W, L), "two targets");
        d.Ok();
        Check(!d.Fail(3, 2, W, L) && !d.Cooling(3, L), "a success forgets the failed targets");
        d = new AfcDefRow();
        Check(!d.Fail(1, 100, W, L) && !d.Fail(2, 50, W, L) && !d.Fail(3, 51, W, L), "clock went back: a failure from the future is dropped");
        d = new AfcDefRow();
        Check(!d.Fail(1, 0, W, L) && !d.Fail(2, 30, W, L) && !d.Fail(1, 50, W, L) && d.Fail(3, 70, W, L),
            "a target failing again keeps its newest time (target 1 at 0 alone would be out of the window at 70)");

        // random model for AfcDefRow: per target its last failure; starts when kDistinct targets are within W, then empties
        Random rd = new Random(4354);
        for (int round = 0; round < 2000; round++)
        {
            AfcDefRow row = new AfcDefRow();
            Dictionary<ulong, long> last = new Dictionary<ulong, long>();
            long until = 0, now = 0;
            for (int i = 0; i < 60; i++)
            {
                now += rd.Next(0, 40);
                int op = rd.Next(10);
                if (op < 8)
                {
                    ulong t = (ulong)rd.Next(1, 6);
                    List<ulong> drop = new List<ulong>();
                    foreach (KeyValuePair<ulong, long> kv in last) if (now - kv.Value > W) drop.Add(kv.Key);
                    foreach (ulong k in drop) last.Remove(k);
                    last[t] = now;
                    bool start = last.Count >= AfcDefRow.kDistinct;
                    if (start) { until = now + L; last.Clear(); }
                    Check(row.Fail(t, now, W, L) == start, "random all-targets fail " + round + "/" + i);
                }
                else if (op < 9) { row.Ok(); last.Clear(); until = 0; }
                Check(row.Cooling(now, L) == (until != 0 && now < until && until - now <= L), "random all-targets cooling " + round + "/" + i);
            }
        }

        // random model: failures kept as a list, a cooldown starts when the last two are within W
        Random rnd = new Random(4343);
        for (int round = 0; round < 2000; round++)
        {
            AfcRow row = new AfcRow();
            List<long> fails = new List<long>();
            long until = 0, now = 0;
            for (int i = 0; i < 60; i++)
            {
                now += rnd.Next(0, 70);
                int op = rnd.Next(10);
                if (op < 7)
                {
                    fails.RemoveAll(t => now - t > W);
                    bool start = fails.Count == 1;
                    if (start) { until = now + L; fails.Clear(); } else fails.Add(now);
                    Check(row.Fail(now, W, L) == start, "random fail " + round + "/" + i);
                }
                else if (op < 8) { row.Ok(); fails.Clear(); until = 0; }
                bool cool = until != 0 && now < until && until - now <= L;
                Check(row.Cooling(now, L) == cool, "random cooling " + round + "/" + i);
            }
        }
        // autonomyfailcooldownhh: a household row refuses only with both switches on, and counts apart from NPC rows
        Check(AfcRow.Verdict(true, false, false) == AfcRow.kRefuse && AfcRow.Verdict(true, false, true) == AfcRow.kRefuse, "NPC row, switch on: refused, hh switch irrelevant");
        Check(AfcRow.Verdict(false, false, true) == AfcRow.kWould, "NPC row, switch off: would");
        Check(AfcRow.Verdict(true, true, true) == AfcRow.kRefuseHh && AfcRow.Verdict(true, true, false) == AfcRow.kRefuseHh, "household row, switch on: refused as NPC rows, counted apart (docs/1024), hh switch irrelevant");
        Check(AfcRow.Verdict(false, true, true) == AfcRow.kWouldHh && AfcRow.Verdict(false, true, false) == AfcRow.kWouldHh, "household row, switch off: would");
        Check(AfcRow.Refused(AfcRow.kRefuse) && AfcRow.Refused(AfcRow.kRefuseHh) && !AfcRow.Refused(AfcRow.kWould) && !AfcRow.Refused(AfcRow.kWouldHh), "only the two refuse verdicts refuse");
        Check(AfcRow.VerdictCounter(AfcRow.kRefuse) == 1360 && AfcRow.VerdictCounter(AfcRow.kWould) == 1361 && AfcRow.VerdictCounter(AfcRow.kRefuseHh) == 5470
            && AfcRow.VerdictCounter(AfcRow.kWouldHh) == 5471, "verdict counters: NPC 1360/1361, household 5470/5471");
        Check(AfcRow.VerdictText(AfcRow.kRefuseHh) == "refused" && AfcRow.VerdictText(AfcRow.kWould) == "would be refused (switch off)"
            && AfcRow.VerdictText(AfcRow.kWouldHh) == "would be refused (household, switch off)", "verdict text");
        // immediate offers: the follow-up head's end (EA's Terrain.Mopping.Run returns true after a failed route)
        Check(AfcRow.FollowUpEnd(false, true, true) == AfcRow.kEndFail && AfcRow.FollowUpEnd(false, false, false) == AfcRow.kEndFail, "follow-up unsucceeded: the usual rules decide");
        // plan-loops-1204b SV natural: the head's last plan is EA's route-fail turn, which succeeds, so the end takes no plan input
        Check(AfcRow.FollowUpEnd(true, true, true) == AfcRow.kEndFail, "follow-up 'succeeded' with RouteFailed: a route failure, whatever the last plan did");
        Check(AfcRow.FollowUpEnd(true, true, false) == AfcRow.kEndNeither, "follow-up 'succeeded' with another exit reason: nothing");
        Check(AfcRow.FollowUpEnd(true, false, false) == AfcRow.kEndOk, "follow-up succeeded with no exit reason: a success");
        // the mop chain of plan-loops-1204: two such ends inside the window start the cooldown, as two unsucceeded heads do
        r = new AfcRow();
        bool c1 = AfcRow.FollowUpEnd(true, true, true) == AfcRow.kEndFail && r.Fail(0, W, L);
        bool c2 = AfcRow.FollowUpEnd(true, true, true) == AfcRow.kEndFail && r.Fail(50, W, L);
        Check(!c1 && c2 && r.Cooling(51, L), "two failed mop runs that EA calls succeeded start the cooldown");
        // a success between them clears the row, and two ends further apart than the window start nothing
        r = new AfcRow();
        r.Fail(0, W, L);
        if (AfcRow.FollowUpEnd(true, false, false) == AfcRow.kEndOk) r.Ok();
        Check(!r.Fail(50, W, L), "failed mop run, mopped run, failed mop run: no cooldown");
        r = new AfcRow();
        r.Fail(0, W, L);
        Check(!r.Fail(W + 1, W, L), "two failed mop runs further apart than the window: no cooldown");
        // autonomyfailcooldownimm off (default): no NPC head enters the immediate-offer rule, so NPCs end as before 2026-12-05
        // (run.ts checks that this gate is the rule's only entry in AutonomyFailCooldown.cs)
        for (int m = 0; m < 4; m++)
            Check(!AfcRow.ImmGate((m & 1) != 0, (m & 2) != 0, false), "any head (household too), autonomyfailcooldownimm off: never taken (autonomous " + (m & 1) + ", hidden " + (m >> 1) + ")");
        Check(AfcRow.ImmGate(true, false, true) && !AfcRow.ImmGate(false, false, true) && !AfcRow.ImmGate(true, true, true)
            && !AfcRow.ImmGate(false, true, true), "any head (household too), autonomyfailcooldownimm on: taken when autonomous and not Hidden");
        // what "as before" is for an NPC's mop head: EA's DeQueue(true) of a recorded pusher's continuation is the pusher row's success
        Check(AfcRow.Row(true, AfcRow.OwnRow(true, false, true), true, false, true) == AfcRow.kPusher, "NPC, switch off: a 'succeeded' failed MopBurnt of a recorded pusher still ends as that row's success");
        Check(AfcRow.Row(true, AfcRow.OwnRow(true, false, true), false, false, true) == AfcRow.kNone, "NPC, switch off: a 'succeeded' failed MopBurnt without a pusher still has no row");
        // coolfree (docs/12806): when the reason is gone, and one try only
        CfrNote n = new CfrNote();
        n.Blocker = 7; n.X = 1f; n.Doors = 3; n.Lot = 5; n.Room = 2;
        Check(!n.Moved(1.4f, 0f, 0f) && n.Moved(1.6f, 0f, 0f) && n.Moved(1f, 3f, 0f), "moved: more than half a metre, height too");
        Check(n.Why(false, 3, 5, 2) == CfrNote.kStays, "nothing changed: the block stays");
        Check(n.Why(true, 4, 6, 1) == CfrNote.kBlocker && n.Why(false, 4, 6, 1) == CfrNote.kDoors, "the room is the last reason");
        Check(n.Why(false, 3, 5, 1) == CfrNote.kRoom && n.Why(false, 3, 6, 2) == CfrNote.kRoom, "another room or lot");
        n.RoomUsed = true;
        Check(n.Why(false, 3, 5, 1) == CfrNote.kStays && n.Why(true, 3, 5, 1) == CfrNote.kBlocker, "the room counts once, the obstacle always");
        n.Blocker = 0;
        Check(n.Why(true, 3, 5, 2) == CfrNote.kStays, "no known obstacle");
        ulong[] who = { 11 };
        long da = CfrNote.Door(1, 2f, 0f, 3f, 3, 0, 36863, null), db = CfrNote.Door(2, 2f, 0f, 3f, 3, 0, 36863, null);
        Check(da != db && da == CfrNote.Door(1, 2f, 0f, 3f, 3, 0, 36863, null), "doors: the same door reads the same");
        Check(da != CfrNote.Door(1, 2f, 0f, 3f, 0, 0, 36863, null) && da != CfrNote.Door(1, 2f, 0f, 3f, 3, 9, 36863, null) && da != CfrNote.Door(1, 2f, 0f, 3f, 3, 0, 4, null)
            && da != CfrNote.Door(1, 2f, 0f, 4f, 3, 0, 36863, null) && da != CfrNote.Door(1, 2f, 0f, 3f, 3, 0, 36863, who), "doors: lock, owner, one way, place and list count");
        r = new AfcRow();
        r.Fail(0, W, L); r.Fail(1, W, L);
        Check(r.Cooling(2, L) && !r.Again, "two failures, no try given before");
        r.Retry(10);
        Check(!r.Cooling(10, L), "lifted");
        Check(r.Fail(20, W, L) && r.Again && r.Until == 20 + L, "one more failure: the full block again");
        r.Retry(30);
        Check(!r.Fail(31 + W, W, L) && r.Fail(32 + W, W, L) && !r.Again, "a try that failed after the window counts as a first failure");
        r.Retry(200); r.Ok();
        Check(!r.Fail(201, W, L), "a success clears the try");
        AfcDefRow q = new AfcDefRow();
        q.Fail(1, 0, W, L); q.Fail(2, 0, W, L);
        Check(q.Fail(3, 0, W, L) && !q.Again, "three targets");
        q.Retry(10);
        Check(!q.Cooling(10, L) && q.Fail(9, 20, W, L) && q.Again && q.Cooling(21, L), "all targets: one more failure on any target blocks again");
        q.Retry(30);
        Check(!q.Fail(9, 31 + W, W, L), "all targets: too late for the try");
        Console.WriteLine(sFail == 0 ? "autonomyfailcooldown self-test: OK" : "autonomyfailcooldown self-test: " + sFail + " FAILED");
        return sFail == 0 ? 0 : 1;
    }
}
