using System;
using System.Collections.Generic;
using Ts3Fixes;

// Self-check of the sliced page-in's pure half (mods/ts3fixes/src/CloudedSlicedCore.cs, docs/384 P1/P3).
static class CloudedSlicedTest
{
    static int sFail;
    static void Check(bool ok, string what) { if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    // 12 checks, budget for 2 a frame, one added every 3rd frame for a while, one of the old ones removed: every one must finish
    static void Starve()
    {
        Check(string.Join(",", Array.ConvertAll(CloudedSlicedCore.WalkOrder(new long[] { 5, 0, 3, 0 }), x => x.ToString())) == "3,1,2,0", "walk order: new newest first, then longest waiting");
        List<int[]> list = new List<int[]>();   // id, passes
        List<long> turn = new List<long>();
        long t = 0; int next = 0, first = -1;
        for (; next < 12; next++) { list.Add(new[] { next, 0 }); turn.Add(0); }
        int frame = 0;
        for (; frame < 400 && list.Count > 0; frame++)
        {
            if (frame % 3 == 0 && frame < 90) { list.Add(new[] { next++, 0 }); turn.Add(0); }
            if (frame == 2) { int r = list.FindIndex(c => c[0] == 1); list.RemoveAt(r); turn.RemoveAt(r); }
            int[][] listed = list.ToArray();
            int done = 0;
            foreach (int j in CloudedSlicedCore.WalkOrder(turn.ToArray()))
            {
                if (done++ == 2) break;
                int i = list.IndexOf(listed[j]);
                turn[i] = ++t;
                if (++list[i][1] == 10) { if (list[i][0] == 0) first = frame; list.RemoveAt(i); turn.RemoveAt(i); }
            }
        }
        Check(list.Count == 0, "starve: every check finishes, left " + list.Count);
        Check(first >= 0 && first < 180, "starve: the first begun finishes within a bound, frame " + first);
    }

    // unbound lots (held before the replay up to 60), perFrame visits a call. born[n] = call the lot's check is made at; calls in
    // [drainAt, drainAt + 3) visit every check (a burst); calls in [stopAt, stopAt + 200) do not run CbRunChecks at all
    static int Held(int[] born, int perFrame, bool byVisits, int drainAt, int stopAt, out int earliest)
    {
        var list = new List<int[]>(); var turn = new List<long>();   // passes, made at, replayed
        long t = 0; int step = 0, frame = 0, added = 0; earliest = int.MaxValue;
        for (; frame < 5000 && (added < born.Length || list.Count > 0); frame++)
        {
            for (; added < born.Length && born[added] <= step; added++) { list.Add(new[] { 0, step, 0 }); turn.Add(0); }
            if (frame >= stopAt && frame < stopAt + 200) continue;
            step++;
            int[][] listed = list.ToArray();
            int left = step >= drainAt && step < drainAt + 3 ? int.MaxValue : perFrame;
            foreach (int j in CloudedSlicedCore.WalkOrder(turn.ToArray()))
            {
                if (left-- == 0) break;
                int[] c = listed[j]; int i = list.IndexOf(c);
                turn[i] = ++t; c[0]++;
                if (c[2] == 1) { list.RemoveAt(i); turn.RemoveAt(i); continue; }
                if (c[0] < 2 || CloudedSlicedCore.HoldAge(c[0], step - c[1], byVisits) < 60) continue;
                c[2] = 1; earliest = Math.Min(earliest, step - c[1]);
            }
        }
        Check(list.Count == 0 && added == born.Length, "held: every lot finishes");
        return frame;
    }

    static void HoldByAge()
    {
        int e, one = Held(new int[1], 1, false, -9, -999, out e);
        Check(one == 61 && e == 60 && Held(new int[1], 1, true, -9, -999, out e) == one, "hold: one lot alone as before, frame " + one);
        int[] twenty = new int[20];
        int slow = Held(twenty, 1, false, -9, -999, out e);
        Check(slow <= 130 && e >= 60, "hold: 20 lots at 1 visit a frame, frame " + slow);
        int two = Held(twenty, 2, false, -9, -999, out e);
        Check(two <= 90 && e >= 60, "hold: 20 lots at 2 visits a frame, frame " + two);
        int fast = Held(twenty, 1000, false, -9, -999, out e);
        Check(fast == 61 && e == 60, "hold: 20 lots all visited each frame, as one lot, frame " + fast);
        int drain = Held(twenty, 1, false, 30, -999, out e);
        Check(drain <= 130 && e >= 60, "hold: a burst of full walks releases nothing early, frame " + drain);
        int stop = Held(twenty, 1, false, -9, 30, out e);
        Check(stop == slow + 200 && e >= 60, "hold: calls not made do not age a check, frame " + stop);
        Held(new[] { 0, 100 }, 1, false, -9, -999, out e);
        Check(e >= 60, "hold: a later lot gets its own wait");
        Check(CloudedSlicedCore.HoldAge(5, 500, true) == 5 && CloudedSlicedCore.HoldAge(5, 500, false) == 500, "hold: pre-start and re-cloud count visits");
    }

    // 20 lots come back at once, one check a frame, each with a leftover data object that only the kill removes
    static void ManyLots()
    {
        var turn = new List<long>(); var list = new List<int[]>();   // [passes, data object left]
        for (int n = 0; n < 20; n++) { list.Add(new[] { 0, 1 }); turn.Add(0); }
        long t = 0; int frame = 0;
        for (; frame < 2000 && list.Count > 0; frame++)
        {
            int i = CloudedSlicedCore.WalkOrder(turn.ToArray())[0];
            int[] c = list[i];
            turn[i] = ++t;
            if (++c[0] == 1) continue;   // the replay
            if (c[1] > 0 && CloudedSlicedCore.WbdKillDue(c[0], 600, true, false)) { c[1] = 0; continue; }
            if (c[1] <= 0 || c[0] >= 600) { list.RemoveAt(i); turn.RemoveAt(i); }
        }
        Check(list.Count == 0 && frame <= 60, "many lots: all 20 finish within 3 visits each, frame " + frame);
        Check(CloudedSlicedCore.WbdKillDue(2, 600, true, false), "data object made by this page-in goes at once");
        Check(!CloudedSlicedCore.WbdKillDue(599, 600, false, false), "origin unknown waits for the ceiling");
        Check(!CloudedSlicedCore.WbdKillDue(599, 600, true, true), "pre-start lot waits before the world start");
        Check(CloudedSlicedCore.WbdKillDue(600, 600, false, false) && CloudedSlicedCore.WbdKillDue(600, 600, true, true), "the ceiling still kills");
        Check(CloudedSlicedCore.WbdStays(false, true, true, true) && CloudedSlicedCore.WbdStays(false, true, false, false), "household lot: not waited for");
        Check(!CloudedSlicedCore.WbdStays(false, false, false, false), "origin unknown: waits (surplus kill at the ceiling)");
        Check(!CloudedSlicedCore.WbdStays(true, true, true, true) && !CloudedSlicedCore.WbdStays(true, false, true, false), "pre-start before world start: waits");
        Check(!CloudedSlicedCore.WbdStays(false, false, true, true), "normal lot, made by this page-in: waits for the kill");
        Check(CloudedSlicedCore.WbdStays(false, false, true, false), "there before the page-in: never killed, not waited for");
    }

    static int Main()
    {
        ManyLots();
        // §3 budget: clamp(W x 1.5 / F, 2, 10); F = (deadline - 1 s) / frame
        Check(CloudedSlicedCore.BudgetMs(600, 61000, 16, false, 0, 0, 0) == 2, "far deadline: floor 2 ms");
        double b = CloudedSlicedCore.BudgetMs(400, 3000, 20, false, 0, 0, 0);   // F = 100, 600/100 = 6
        Check(Math.Abs(b - 6) < 1e-9, "mid deadline: W*1.5/F (" + b + ")");
        Check(CloudedSlicedCore.BudgetMs(600, 1500, 20, false, 0, 0, 0) == 8, "near deadline: cap 8 ms");
        Check(CloudedSlicedCore.BudgetMs(600, 500, 20, false, 0, 0, 0) == 8, "past the margin: 8 ms");
        Check(CloudedSlicedCore.BudgetMs(600, 3000, 0, false, 0, 0, 0) > 0, "frame 0 does not divide by zero");
        Check(CloudedSlicedCore.BudgetMs(600, 3000, 20, false, 0, 0, 1) == 1, "forced 1 ms replaces the formula (boundary: any forced value > 0)");
        Check(CloudedSlicedCore.BudgetMs(2, 1020, 20, false, 0, 0, 0) == 8, "deadline minus margin exactly one frame: cap 8 ms (boundary t <= frame)");
        Check(CloudedSlicedCore.BudgetMs(600, 3000, 20, true, 1, 0, 0) == 1 && Math.Abs(CloudedSlicedCore.BudgetMs(600, 3000, 20, true, 30, 0, 0) - 2.4) < 1e-9 && CloudedSlicedCore.BudgetMs(100, 3000, 20, true, 30, 0, 0) == 2
            && CloudedSlicedCore.BudgetMs(9000, 3000, 20, true, 30, 0, 0) == 8 && CloudedSlicedCore.BudgetMs(600, 3000, 20, true, -3, 0, 0) == 0, "preload: 2 ms, up to 8 for much work, never over the slack or negative");
        Check(CloudedSlicedCore.BudgetMs(600, 3000, 20, true, 4, 1, 0) == 8 && CloudedSlicedCore.BudgetMs(600, 3000, 20, false, 0, 2, 2) == 8, "household wait 8, also past the cap, over the forced knob");
        Check(CloudedSlicedCore.BudgetMs(600, 3000, 20, false, 0, 0, 2) == 2, "forced knob replaces the formula");
        // ETA
        Check(Math.Abs(CloudedSlicedCore.EtaMs(14, 1) - 10000) < 1e-6, "14 m at normal speed = 10 s");
        Check(CloudedSlicedCore.EtaMs(14, 3) < CloudedSlicedCore.EtaMs(14, 1) && CloudedSlicedCore.EtaMs(0, 1) == 0, "faster speed, shorter ETA; 0 m = 0");
        // EDF
        Check(CloudedSlicedCore.Pick(new[] { 2, 0, 1 }, new long[] { 1, 9, 2 }, new float[] { 0, 0, 0 }) == 1, "household class first");
        Check(CloudedSlicedCore.Pick(new[] { 0, 0 }, new long[] { 9, 3 }, new float[] { 0, 5 }) == 1, "earliest deadline within the class");
        Check(CloudedSlicedCore.Pick(new[] { 2, 2 }, new long[] { long.MaxValue, long.MaxValue }, new float[] { 50, 10 }) == 1, "then nearest");
        Check(CloudedSlicedCore.Pick(new int[0], new long[0], new float[0]) == -1, "empty");
        // edge wait (Rodney 12-07: at most 5 s, then keep loading, never stranded)
        Check(CloudedSlicedCore.WaitState(0) == 1 && CloudedSlicedCore.WaitState(4999) == 1, "waiting under 5 s");
        Check(CloudedSlicedCore.WaitState(5000) == 2 && CloudedSlicedCore.WaitState(29999) == 2, "past the cap");
        Check(CloudedSlicedCore.WaitState(30000) == 3, "hard cap flushes");
        Check(CloudedSlicedCore.RouteWaitMore(3000, 1000, 0) && !CloudedSlicedCore.RouteWaitMore(500, 1000, 0) && !CloudedSlicedCore.RouteWaitMore(3000, 1000, 5000), "route wait: only while work > trip, at most 5 s");
        Check(CloudedSlicedCore.LeftRealMs(350, 35, 25) > 350 && CloudedSlicedCore.LeftRealMs(0, 35, 25) == 0, "real time left includes the live frame");
        // §13.2 player pause: idle-frame budget 25 ms, the forced knob only lowers it
        Check(CloudedSlicedCore.PausedBudgetMs(0) == 25 && CloudedSlicedCore.PausedBudgetMs(2) == 2 && CloudedSlicedCore.PausedBudgetMs(80) == 25, "paused budget: 25 ms cap");
        // reveal order: CbRunChecks walks from the end, so the most urgent is appended last; a waiting household Sim beats every class
        Check(CloudedSlicedCore.RevealKey(true, 3) < CloudedSlicedCore.RevealKey(false, 0), "waiting household first");
        int[] o = CloudedSlicedCore.RevealAppendOrder(new[] { 1, -1, 3, 1 });
        Check(o.Length == 4 && o[0] == 2 && o[1] == 3 && o[2] == 0 && o[3] == 1, "append order: fill, then camera (first parked nearer the end), household last (" + string.Join(",", Array.ConvertAll(o, x => x.ToString())) + ")");
        Check(CloudedSlicedCore.RevealAppendOrder(new int[0]).Length == 0, "reveal order: empty");
        Starve();
        HoldByAge();
        // stale queued entry (docs/370, 1208t hbdock): the unit partner is queued, then paged whole by its unit
        {
            const ulong A = 0xA1, B = 0xB2, F = 0xF3, L = 0xC4;
            SpiIdOf<ulong> idOf = x => x;
            System.Collections.Generic.HashSet<ulong> clouded = new System.Collections.Generic.HashSet<ulong> { A, B };
            SpiPred isClouded = x => clouded.Contains(x);
            System.Collections.Generic.List<ulong> q = new System.Collections.Generic.List<ulong> { A, B };
            Check(CloudedSlicedCore.Pipeline(false, false, q, idOf, B, isClouded) && CloudedSlicedCore.Queued(q, idOf, A, isClouded), "queued clouded lot is in the pipeline");
            clouded.Remove(B);   // paged whole by the unit: row gone, entry still queued
            Check(!CloudedSlicedCore.Pipeline(false, false, q, idOf, B, isClouded), "stale queued entry (row gone) is not in the pipeline: no refusal, no SpiOwnsDest");
            Check(CloudedSlicedCore.Pipeline(false, false, q, idOf, A, isClouded), "the other queued clouded lot stays in the pipeline");
            Check(CloudedSlicedCore.Pipeline(true, false, q, idOf, B, isClouded) && CloudedSlicedCore.Pipeline(false, true, q, idOf, F, isClouded), "frozen (Loading) and in-flight lots count whatever the row says");
            Check(CloudedSlicedCore.Cancel(q, idOf, F) == 0 && CloudedSlicedCore.Cancel(q, idOf, L) == 0 && q.Count == 2, "cancel of the in-flight / frozen lot touches nothing (never queued)");
            Check(CloudedSlicedCore.Cancel(q, idOf, B) == 1 && q.Count == 1 && q[0] == A, "cancel drops only the paged lot's queued entry");
            Check(CloudedSlicedCore.Cancel(q, idOf, B) == 0, "cancel twice is a no-op");
            q.Add(B); q.Add(0xD5);   // two stale entries (B: no row, D5: no row), A still clouded
            Check(CloudedSlicedCore.Purge(q, idOf, isClouded) == 2 && q.Count == 1 && q[0] == A, "purge drops every stale entry, keeps the live one (runs even with CbStep returning early)");
            Check(CloudedSlicedCore.Purge(q, idOf, isClouded) == 0, "purge of a clean queue drops nothing");
        }
        Check(CloudedSlicedCore.QuitCancels(true, false) && CloudedSlicedCore.QuitCancels(false, true) && !CloudedSlicedCore.QuitCancels(false, false), "docs/384 §16: world or game shutdown cancels, live / travel does not");
        // H1 / H2 actions: a household (player) Sim waits only with the ETA on and for a clouded destination, an NPC is refused only onto a Loading lot
        Check(CloudedSlicedCore.RunAct(true, false, true) == CloudedSlicedCore.kActWait && CloudedSlicedCore.RunAct(true, true, false) == CloudedSlicedCore.kActRun, "RunAct: player waits with the ETA on, runs with it off (never refused)");
        Check(CloudedSlicedCore.RunAct(false, true, true) == CloudedSlicedCore.kActRefuse && CloudedSlicedCore.RunAct(false, false, true) == CloudedSlicedCore.kActRun, "RunAct: NPC refused onto a Loading lot, else runs");
        Check(CloudedSlicedCore.QueueAct(true, false, true, true) == CloudedSlicedCore.kActWait && CloudedSlicedCore.QueueAct(true, false, true, false) == CloudedSlicedCore.kActRun && CloudedSlicedCore.QueueAct(true, false, false, true) == CloudedSlicedCore.kActRun, "QueueAct: player waits only for a clouded destination with the ETA on");
        Check(CloudedSlicedCore.QueueAct(false, true, true, true) == CloudedSlicedCore.kActRefuse && CloudedSlicedCore.QueueAct(true, true, true, false) == CloudedSlicedCore.kActRun, "QueueAct: NPC refused onto Loading, player never");
        // read slicing: one record at least, then until the budget; pass 0 then pass 1, each from the last record down, then done
        Check(CloudedSlicedCore.ReadSliceMore(0, 999, 100) && CloudedSlicedCore.ReadSliceMore(3, 99, 100) && !CloudedSlicedCore.ReadSliceMore(3, 100, 100), "ReadSliceMore: first record always, then under budget");
        {
            var c = new CloudedSlicedCore.ReadCursor(2); int ix, ps; string seq = "";
            while (CloudedSlicedCore.ReadNext(c, out ix, out ps)) seq += ps + ":" + ix + " ";
            Check(seq == "0:1 0:0 1:1 1:0 " && CloudedSlicedCore.ReadDone(c) && !CloudedSlicedCore.ReadNext(c, out ix, out ps), "ReadNext: precreate 1,0 then create 1,0, then done (" + seq + ")");
            Check(CloudedSlicedCore.ReadDone(new CloudedSlicedCore.ReadCursor(0)) && CloudedSlicedCore.ReadDone(null), "ReadDone: empty and null cursors are done");
        }
        // AW34: why a sliced ask is left out (order: hold, wait, stuck drop, save-load deferred), and the lag requeue
        Check(CloudedSlicedCore.WantNo(false, false, false, false) == null, "WantNo: nothing in the way = queued");
        Check(CloudedSlicedCore.WantNo(true, true, true, true) == "save-guard-hold" && CloudedSlicedCore.WantNo(false, true, true, true) == "save-guard-wait"
            && CloudedSlicedCore.WantNo(false, false, true, true) == "recloud-drop-stuck" && CloudedSlicedCore.WantNo(false, false, false, true) == "save-load-deferred", "WantNo: each reason, in order");
        Check(CloudedSlicedCore.RequeueLag(true, true, false), "RequeueLag: a settle wait of a clouded lot not queued goes back");
        Check(!CloudedSlicedCore.RequeueLag(false, true, false), "RequeueLag: a counted refusal (no settle) is not requeued here");
        Check(!CloudedSlicedCore.RequeueLag(true, false, false), "RequeueLag: a lot whole by now is not requeued");
        Check(!CloudedSlicedCore.RequeueLag(true, true, true), "RequeueLag: never a second entry");
        // lines (queue regexes in run.ts)
        Console.WriteLine("LINE " + CloudedSlicedCore.ActivatedLine(0x7D6F001A00D62480UL, 1, 612.4, 694, 694, 1840, "single"));
        Console.WriteLine("LINE " + CloudedSlicedCore.ActivatedLine(0x7D6F001A00D62480UL, 1, 612.4, 694, 694, 5020, "ceiling"));
        Console.WriteLine("LINE " + CloudedSlicedCore.WaitLine(0x7D6F001A00D62480UL, 5003, "run"));
        Console.WriteLine("LINE " + CloudedSlicedCore.CeilingLine(0x7D6F001A00D62480UL, 0));
        Console.WriteLine("LINE " + CloudedSlicedCore.FallbackLine(4));
        Console.WriteLine("LINE " + CloudedSlicedCore.PausedLoadLine(0x7D6F001A00D62480UL, 2310.4));
        Console.WriteLine("LINE " + CloudedSlicedCore.RevealLine(1));
        Console.WriteLine("LINE " + CloudedSlicedCore.ActivatedLine(0x7D6F001A00D62480UL, 1, 612.4, 694, 694, 9100, "unpause"));
        Console.WriteLine("LINE " + CloudedSlicedCore.QuitCancelLine(0x7D6F001A00D62480UL, 1, 2));
        Console.WriteLine("LINE " + CloudedSlicedCore.LagLine(0x08F30052956C2AB0UL, "view", "recloud-in", true));
        Console.WriteLine("LINE " + CloudedSlicedCore.RequeueLine(0x08F30052956C2AB0UL, "view", 1));
        Console.WriteLine("LINE " + CloudedSlicedCore.NotQueuedLine(0x08F30052956C2AB0UL, "save-guard-hold"));
        Console.WriteLine(sFail == 0 ? "cloudedsliced core ok" : "cloudedsliced core FAIL " + sFail);
        return sFail == 0 ? 0 : 1;
    }
}
