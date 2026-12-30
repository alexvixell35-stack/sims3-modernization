using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // .NET 3.5 game mscorlib has no Func<>
    public delegate ulong SpiIdOf<T>(T t);
    public delegate bool SpiPred(ulong id);
    // docs/384 P1/P3 pure half (no game types: tools/selftest/cloudedsliced compiles it alone). Budget per frame, earliest
    // deadline first, ETA from distance, the edge-wait states, the log lines. The P4 ring (another lane) adds its own rules.
    public static class CloudedSlicedCore
    {
        // §3 / §5 budgets (ms per frame)
        public const double kMinMs = 2, kMaxMs = 8;   // during play: 2 wanted, 8 at most, also for a waiting household Sim (was 35, past its cap 50)
        public const double kPreloadSpanMs = 7500;   // a preload takes 2 ms a frame, more only if its work would not fit in this time
        public const double kEdgeCapMs = 5000;       // Rodney 12-07: a household Sim waits at most 5 s, game running
        public const double kHardCapMs = 30000;      // past the cap the Sim keeps waiting while loading at kMaxMs; this long ends it with a flush
        public const double kDeadlineMarginMs = 1000;
        public const double kWorkFactor = 1.5;       // §3: estimated work x 1.5 until M0 measures it [inferred]
        public const double kWalkMps = 1.4;          // [inferred] walk speed; car legs are faster, so the ETA errs short (more budget)
        // priority classes, lower first
        public const int kPrioHousehold = 0, kPrioCamera = 1, kPrioRing = 2, kPrioFill = 3;

        // real-time speed of the sim clock per game speed (Pause 0, Normal 1, Double, Triple, Skip) [inferred, rounded up: a short ETA
        // only gives more budget]
        public static double SpeedFactor(int speed)
        {
            switch (speed) { case 1: return 1; case 2: return 2.5; case 3: return 4; case 4: return 12; default: return 1; }
        }

        // ETA in real ms for a walk of distM metres at the given game speed
        public static double EtaMs(double distM, int speed)
        {
            if (distM <= 0) return 0;
            return distM / kWalkMps * 1000.0 / SpeedFactor(speed);
        }

        // §3: b = clamp(W / F, 2, 8), F = frames until the deadline minus 1 s. Waiting household Sim: 8.
        // Preload (no deadline): the same with kPreloadSpanMs, never more than the slack. forcedMs > 0 (tuning kCloudedSliceBudgetMs) replaces the deadline / preload formula.
        public static double BudgetMs(double workMs, double deadlineInMs, double frameMs, bool preload, double slackMs, int waitState, double forcedMs)
        {
            if (waitState > 0) return kMaxMs;
            if (forcedMs > 0) return forcedMs;
            if (frameMs <= 0) frameMs = 16;
            if (preload) return Math.Max(0, Math.Min(slackMs, Math.Max(kMinMs, Math.Min(kMaxMs, workMs * kWorkFactor * frameMs / kPreloadSpanMs))));
            double t = deadlineInMs - kDeadlineMarginMs;
            if (t <= frameMs) return kMaxMs;
            double f = t / frameMs;
            return Math.Max(kMinMs, Math.Min(kMaxMs, workMs * kWorkFactor / f));
        }

        // §13.2 player pause: frames are idle, so a larger slice, capped so the paused UI stays responsive. The forced knob only lowers it.
        public const double kPausedMs = 25;
        public static double PausedBudgetMs(double forcedMs) { return forcedMs > 0 ? Math.Min(forcedMs, kPausedMs) : kPausedMs; }

        // §13.2 reveal at unpause: lower key first (a waiting household Sim -1, then the request class 0..3)
        public static int RevealKey(bool householdWaits, int prio) { return householdWaits ? -1 : prio; }
        // order to walk the page-in checks: the longest not walked first, ties (new ones: turn 0) newest first. The walk stops at its
        // frame budget, so a fixed newest-first order left the oldest checks without a pass while newer ones waited.
        public static int[] WalkOrder(long[] turns)
        {
            int[] o = new int[turns.Length];
            for (int i = 0; i < o.Length; i++) o[i] = i;
            Array.Sort(o, delegate(int a, int b) { int c = turns[a].CompareTo(turns[b]); return c != 0 ? c : b.CompareTo(a); });
            return o;
        }

        // age of a check for the unbound hold before its replay: CbRunChecks calls since the check was made, not its own visits,
        // which shrink as more lots load at once (20 lots at 1-2 visits a frame turned 60 into 600+ frames). One lot alone: the same
        public static int HoldAge(int passes, long steps, bool byVisits) { return byVisits ? passes : (int)Math.Min(steps, int.MaxValue); }

        // may a replayed check's leftover data object be destroyed now? Origin known: at once (nothing else removes it), but not on a
        // pre-start lot before EA's world start (docs/370 §146). Otherwise only at the ceiling.
        public static bool WbdKillDue(int passes, int ceiling, bool originKnown, bool preStartWaiting)
        {
            return passes >= ceiling || (originKnown && !preStartWaiting);
        }

        // a live data object after the replay that nothing will ever destroy: not waited for. Before world start on a pre-start lot
        // EA's StartupComplete still will; origin unknown can still go by the surplus rule at the ceiling.
        public static bool WbdStays(bool preStartWaiting, bool householdLot, bool originKnown, bool madeByPageIn)
        {
            return !preStartWaiting && (householdLot || (originKnown && !madeByPageIn));
        }

        // order to append the parked checks to sCbChecks: CbRunChecks walks from the end, so the most urgent goes last.
        // Stable: equal keys keep their parked order (the first parked is checked first).
        public static int[] RevealAppendOrder(int[] keys)
        {
            int[] o = new int[keys.Length];
            for (int i = 0; i < o.Length; i++) o[i] = i;
            // insertion sort, keys descending; ties: later index first (so the earlier one ends up nearer the end)
            for (int i = 1; i < o.Length; i++)
            {
                int v = o[i], j = i - 1;
                while (j >= 0 && (keys[o[j]] < keys[v] || (keys[o[j]] == keys[v] && o[j] < v))) { o[j + 1] = o[j]; j--; }
                o[j + 1] = v;
            }
            return o;
        }

        // EDF: priority class, then deadline, then distance; returns the index or -1
        public static int Pick(int[] prio, long[] deadlineUs, float[] dist)
        {
            int best = -1;
            for (int i = 0; i < prio.Length; i++)
            {
                if (best < 0) { best = i; continue; }
                if (prio[i] != prio[best]) { if (prio[i] < prio[best]) best = i; continue; }
                if (deadlineUs[i] != deadlineUs[best]) { if (deadlineUs[i] < deadlineUs[best]) best = i; continue; }
                if (dist[i] < dist[best]) best = i;
            }
            return best;
        }

        // §5 edge wait: 0 = waiting (35 ms), 2 = past the 5 s cap (50 ms, Sim still waits for the native part), 3 = hard cap (flush now)
        public static int WaitState(double waitedMs)
        {
            if (waitedMs >= kHardCapMs) return 3;
            return waitedMs >= kEdgeCapMs ? 2 : 1;
        }

        // H1 (SpiRunHook) on a lot in the sliced pipeline: an NPC onto a Loading lot is refused (its vanilla re-plan), else runs; a
        // household / selected / unknown-scope Sim (player = IsPlayerSim; HouseholdToo never lifts it: a refusal is a skip) is
        // never refused: it waits for Loaded with the ETA on (the edge wait, capped), else runs
        // docs/370 stale queued lot (1208t hbdock, IP): the pipeline holds a lot while it is loading, in flight, or queued with its
        // row still clouded. A queued entry whose row left the clouded set (paged whole by a unit partner, sync venue page-in, ...) is
        // stale: it never counts (readers refuse / wait on SpiPipeline), is dropped by Cancel when the lot pages in, and by Purge each frame.
        public static bool Pipeline<T>(bool loading, bool flight, List<T> q, SpiIdOf<T> idOf, ulong id, SpiPred clouded)
        {
            if (loading || flight) return true;
            for (int i = 0; i < q.Count; i++) if (idOf(q[i]) == id) return clouded(id);
            return false;
        }
        public static bool Queued<T>(List<T> q, SpiIdOf<T> idOf, ulong id, SpiPred clouded) { return Pipeline(false, false, q, idOf, id, clouded); }
        // queued entries only: the lot in flight and a frozen (Loading) lot are never in the queue, so they are never touched
        public static int Cancel<T>(List<T> q, SpiIdOf<T> idOf, ulong id) { int n = 0; for (int i = q.Count - 1; i >= 0; i--) if (idOf(q[i]) == id) { q.RemoveAt(i); n++; } return n; }
        public static int Purge<T>(List<T> q, SpiIdOf<T> idOf, SpiPred live) { int n = 0; for (int i = q.Count - 1; i >= 0; i--) if (!live(idOf(q[i]))) { q.RemoveAt(i); n++; } return n; }

        public const int kActRun = 0, kActRefuse = 1, kActWait = 2;
        public static int RunAct(bool player, bool loading, bool etaOn)
        {
            if (!player) return loading ? kActRefuse : kActRun;
            return etaOn ? kActWait : kActRun;
        }

        // H2 (R12: VgInsert refuses, SpiQueueWant queues): an NPC queueing onto a Loading lot is refused; a player Sim's destination that is still clouded is
        // queued with its ETA (kActWait = want the lot, the insert goes on); nothing else changes
        public static int QueueAct(bool player, bool loading, bool etaOn, bool clouded)
        {
            if (!player) return loading ? kActRefuse : kActRun;
            return etaOn && clouded ? kActWait : kActRun;
        }

        // the route wait (P3): wait only while the work left is longer than the trip, at most the cap
        public static bool RouteWaitMore(double leftMs, double etaMs, double waitedMs) { return leftMs > etaMs && waitedMs < kEdgeCapMs; }

        // work left at the edge budget: est ms of native work left, spread at b per live frame of f0 ms -> real ms
        public static double LeftRealMs(double workLeftMs, double budgetMs, double frameMs)
        {
            if (workLeftMs <= 0) return 0;
            if (budgetMs <= 0) return double.MaxValue;
            return workLeftMs / budgetMs * (budgetMs + Math.Max(1, frameMs));
        }

        static string Hex(ulong id) { return "0x" + id.ToString("X16"); }
        public static string ActivatedLine(ulong id, int ticks, double maxTickMs, int hidden, int restored, double totalMs, string path)
        {
            return "sliced-pagein: activated lot=" + Hex(id) + " ticks=" + ticks + " max-tick-ms=" + maxTickMs.ToString("F1") + " hidden=" + hidden
                + " restored=" + restored + " total-ms=" + totalMs.ToString("F0") + " path=" + path;
        }
        public static string WaitLine(ulong id, double ms, string why) { return "sliced-pagein: hh-wait lot=" + Hex(id) + " ms=" + ms.ToString("F0") + " why=" + why; }
        public static string CeilingLine(ulong id, double leftMs) { return "sliced-pagein: hh-ceiling lot=" + Hex(id) + " left-ms=" + leftMs.ToString("F0"); }
        // docs/384 §16: the world is going away (main menu, exit, another save): records dropped, not finished (no native, no
        // flag calls; native drops the page-in in flight at CloudedIc.Quit). Travel is not here: its save flush runs first.
        public static bool QuitCancels(bool worldShuttingDown, bool gameShuttingDown) { return worldShuttingDown || gameShuttingDown; }
        public static string QuitCancelLine(ulong flight, int loading, int queued) { return "sliced-pagein: quit-cancel lot=" + Hex(flight) + " loading=" + loading + " queued=" + queued + " (no flush at quit)"; }
        public static string RefuseLine(ulong id, string who) { return "sliced-pagein: npc-refused lot=" + Hex(id) + " via=" + who; }
        public static string PreloadLine(ulong id, float distM) { return "sliced-pagein: preload lot=" + Hex(id) + " dist=" + distM.ToString("F0"); }
        public static string PausedLoadLine(ulong id, double ms) { return "clouded-sliced: paused-load lot=" + Hex(id) + " ms=" + ms.ToString("F0"); }
        public static string RevealLine(int n) { return "clouded-sliced: reveal-at-unpause n=" + n; }
        public static string FallbackLine(int version) { return "sliced-pagein: p2 missing (native ic version " + version + " < 5), single-call page-in"; }

        // AW34 (ip-clouded-sweep-1215, Nautical Museum 0x08F30052956C2AB0 "no pagein line in 120 s"): the silent ends of a sliced ask.
        // Why SpiWantLot leaves a clouded lot out of the queue (null = it is queued, or already loading / in flight). Order as the old
        // one-line test: save-guard hold, save-guard backoff, a stuck re-cloud drop, a save-load deferred row (one-call bind).
        public static string WantNo(bool sgHold, bool sgWait, bool dropStuck, bool saveLoadDeferred)
        {
            if (sgHold) return "save-guard-hold";
            if (sgWait) return "save-guard-wait";
            if (dropStuck) return "recloud-drop-stuck";
            if (saveLoadDeferred) return "save-load-deferred";
            return null;
        }
        // a flight whose CbPageIn ended in a settle wait (docs/370 §58 lag: "tried again next frame", no failure counted, no line) goes
        // back in the queue. Before, a one-shot ask (harness recloud-in, a ring or camera ask with the fill held) had nobody to ask
        // again: no pagein line ever. The wait keeps its ceiling (CloudedCore.SettleWait: 60 tries, 600 for the household lag).
        public static bool RequeueLag(bool settling, bool stillClouded, bool queued) { return settling && stillClouded && !queued; }
        // once per lot and settle run: the lag that held the page-in back (view / destroy / household), and the path
        public static string LagLine(ulong id, string lag, string why, bool sliced)
        {
            return "cloudedborn: pagein-lag lot=" + Hex(id) + " lag=" + lag + " why=" + why + " path=" + (sliced ? "sliced" : "single") + " (tried again, no failure counted)";
        }
        public static string RequeueLine(ulong id, string lag, int tries) { return "sliced-pagein: requeued lot=" + Hex(id) + " lag=" + lag + " tries=" + tries; }
        public static string NotQueuedLine(ulong id, string reason) { return "recloud: in lot=" + Hex(id) + " not queued: " + reason; }
        public static string DroppedLine(ulong id, string reason, string why) { return "sliced-pagein: dropped lot=" + Hex(id) + " reason=" + reason + " why=" + why; }

        // docs/370 §155 read slicing: EA's PersistReader.ReadObjects order, resumable. Pass 0 = Precreate, pass 1 = Create, each from
        // the last record down to 0 (decompiled ScriptCore PersistReader.ReadObjects; EA 1.69 has the same members, enum values and IL lengths) [verified, reflection]. Pass 2 = done.
        public sealed class ReadCursor { public int Count, Pass, Next; public ReadCursor(int count) { Count = count; Pass = count > 0 ? 0 : 2; Next = count - 1; } }
        public static bool ReadDone(ReadCursor c) { return c == null || c.Pass >= 2; }
        public static bool ReadNext(ReadCursor c, out int index, out int pass)
        {
            index = -1; pass = -1;
            if (ReadDone(c)) return false;
            index = c.Next; pass = c.Pass;
            if (--c.Next < 0) { c.Pass++; c.Next = c.Count - 1; }
            return true;
        }
        // one read slice: at least one record, then more while the slice is under its budget (a record pulls its references in by
        // EA's recursion, so a slice can pass the budget by one record's graph)
        public static bool ReadSliceMore(int doneInSlice, long elapsedUs, long budgetUs) { return doneInSlice == 0 || elapsedUs < budgetUs; }
        public static string ReadDoneLine(ulong id, int records, int slices, long maxSliceUs, string how)
        {
            return "sliced-pagein: read-sliced lot=" + Hex(id) + " records=" + records + " slices=" + slices + " max-slice-us=" + maxSliceUs + " end=" + how;
        }
    }
}
// mutant: ["stale queued lot counts as in the pipeline","for (int i = 0; i < q.Count; i++) if (idOf(q[i]) == id) return clouded(id);","for (int i = 0; i < q.Count; i++) if (idOf(q[i]) == id) return true;"]
// mutant: ["lot in flight not counted","if (loading || flight) return true;","if (loading) return true;"]
// mutant: ["purge drops live entries","if (!live(idOf(q[i]))) { q.RemoveAt(i); n++; }","if (live(idOf(q[i]))) { q.RemoveAt(i); n++; }"]
// mutant: ["cancel stops after the first entry","if (idOf(q[i]) == id) { q.RemoveAt(i); n++; } return n; }","if (idOf(q[i]) == id) { q.RemoveAt(i); n++; break; } return n; }"]
// mutant: ["edge cap reached one tick late","return waitedMs >= kEdgeCapMs ? 2 : 1;","return waitedMs > kEdgeCapMs ? 2 : 1;"]
// mutant: ["household Sim never waits at run","return etaOn ? kActWait : kActRun;","return kActRun;"]
// mutant: ["queue wait without clouded check","return etaOn && clouded ? kActWait : kActRun;","return etaOn ? kActWait : kActRun;"]
// mutant: ["route wait ignores the cap","return leftMs > etaMs && waitedMs < kEdgeCapMs;","return leftMs > etaMs;"]
// mutant: ["read slice may do zero records","return doneInSlice == 0 || elapsedUs < budgetUs;","return elapsedUs < budgetUs;"]
// mutant: ["read pass 1 skipped","if (--c.Next < 0) { c.Pass++;","if (--c.Next < 0) { c.Pass += 2;"]
// mutant: ["requeue ignores a queued flight","return settling && stillClouded && !queued; }","return settling && stillClouded; }"]
// mutant: ["requeue of a lot no longer clouded","return settling && stillClouded && !queued; }","return settling && !queued; }"]
// mutant: ["save-guard hold named as wait","if (sgHold) return \"save-guard-hold\";","if (sgHold) return \"save-guard-wait\";"]
// mutant: ["stuck drop checked before save-guard","if (sgWait) return \"save-guard-wait\";","if (dropStuck) return \"recloud-drop-stuck\";"]
