using System;
using System.Collections.Generic;
#if !SAVEALL_TEST
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
#endif

namespace Ts3Fixes
{
    // docs/370 §67 save-complete (switch kCloudedSaveComplete, default off; Rodney 2026-12-05, §53.2 option A). Before EA writes a
    // save, every lot that is out (born, vacant, re-clouded page or same rows) pages in, so the .sims3 holds every lot as a
    // vanilla save does and loads without the mod. After a game save the same lots re-cloud one per step through the re-cloud
    // path (RcOut: household / selected / unknown-scope rules and the de-sim stub apply; an untouched born lot writes a same row,
    // i.e. a born row from the world file). Travel saves page in at once (no wait) and do not re-cloud: the world is leaving.
    // Pure rules here (selftest tools/selftest/savecomplete); the game side below.
    public static class SaveAllCore
    {
        public const long kRetryUs = 60000000L;   // a lot refused "desim in flight (retry)" is tried again for up to 60 s

        // docs/370 §247: clouding implies save-complete while kCloudedNoEmptyLot is on, else EA writes the out lots empty
        // mutant: ["clouding no longer implies save-complete: out lots are written empty", "(complete || noEmptyLot)", "complete"]
        public static bool On(bool born, bool complete, bool noEmptyLot) { return born && (complete || noEmptyLot); }

        // what to do with one lot after its re-cloud op answered: 0 re-clouded, 1 stays in (refused or failed), 2 try again later
        public static int After(string answer, long firstUs, long nowUs)
        {
            if (answer == null) return 1;
            if ((answer.Contains("recloud out lot=") || answer.Contains("recloud unit out unit=")) && !answer.Contains("FAIL")) return 0;
            if (answer.Contains("(retry)") && nowUs - firstUs < kRetryUs) return 2;
            return 1;
        }

        // docs/1056 H1 (kCloudedSliceSaveComplete): a sliced walk that went stale or ran out of freeze time, a freeze a save ended, or a
        // "(retry)" refusal past kRetryUs (one walk may take 10-25 s) is a counted retry: kWalkRetries per lot, each with a new window
        public const int kWalkRetries = 3;
        public static bool WalkFailed(string a)
        {
            return a != null && (a.Contains("walk stale") || a.Contains("cancelled (frozen-timeout)") || a.Contains("cancelled (save)"));
        }

        public static bool Counted(string a, long firstUs, long nowUs)
        {
            return WalkFailed(a) || (a != null && a.Contains("(retry)") && nowUs - firstUs >= kRetryUs);
        }

        public static int AfterSliced(string answer, int triesUsed, long firstUs, long nowUs)
        {
            return Counted(answer, firstUs, nowUs) ? (triesUsed < kWalkRetries ? 2 : 1) : After(answer, firstUs, nowUs);
        }

        // lots= when a second save carries lots over: every queued lot and the running one end as reclouded or refused
        public static int BatchLots(List<ulong> next, bool running) { return next.Count + (running ? 1 : 0); }

        // a second save keeps the lots still queued: the queued ones first, then the newly paged in, none twice
        public static List<ulong> Carry(List<ulong> queued, List<ulong> pagedIn)
        {
            List<ulong> q = new List<ulong>(queued);
            foreach (ulong id in pagedIn) if (!q.Contains(id)) q.Add(id);
            return q;
        }

        public static string Line(int lots, double pageInMs, string recloudMs, string save, int left, int reclouded, int refused)
        {
            return "clouded-savecomplete: lots=" + lots + " pagein-ms=" + pageInMs.ToString("F1") + " recloud-ms=" + recloudMs + " save=" + save
                + " left=" + left + " reclouded=" + reclouded + " refused=" + refused;
        }
    }

#if !SAVEALL_TEST
    public static partial class Fixes
    {
        static bool ScOn() { return SaveAllCore.On(ShortcutOn("cloudedborn"), Instantiator.kCloudedSaveComplete, Instantiator.kCloudedNoEmptyLot); }

        static readonly List<ulong> sScQueue = new List<ulong>();
        static readonly Dictionary<ulong, long> sScFirst = new Dictionary<ulong, long>(), sScDue = new Dictionary<ulong, long>();
        static readonly Dictionary<ulong, int> sScTries = new Dictionary<ulong, int>();   // walk retries used per lot
        // docs/1056 H1 step cost, both switch arms, reset per save: longest RcStep of a save-complete lot, their sum, their number
        const int kScStepMax = 9661, kScStepTotal = 9662, kScSteps = 9663, kScWalkRetry = 9664;
        static string sScOp;
        static long ScCostT0() { return sScRunning != 0 && sRcJob == sScOp && !RcPaused() ? CbNowUs() : 0; }
        static void ScCost(long t0)
        {
            if (t0 == 0) return;
            int us = (int)Math.Min(int.MaxValue, CbNowUs() - t0);
            int[] c = PatchCounters();
            if (us > c[kScStepMax]) c[kScStepMax] = us;
            c[kScStepTotal] += us; c[kScSteps]++;
        }
        static string ScCostLine()
        {
            int[] c = PatchCounters();
            return " max-step-us=" + c[kScStepMax] + " total-us=" + c[kScStepTotal] + " steps=" + c[kScSteps] + " walk-retries=" + c[kScWalkRetry];
        }
        static ulong sScRunning;
        static bool ScSlices(ulong id) { return Instantiator.kCloudedSliceSaveComplete && id != 0 && id == sScRunning; }
        static bool sScHold;   // harness savecomplete-hold: the re-cloud waits so a step can read the in state after the save
        static int sScLots, sScReclouded, sScRefused, sScLeft;
        static double sScPageMs;
        static string sScSave;
        static long sScT0;
        static int sScWalkU0, sScWalkS0; static long sScWalkUs0;   // docs/1056 step 1: house walk totals when the pass began (RcWalkNote)
        static string ScWalkTail() { return CostLinesCore.WalkTail(sRcWalksUnsliced - sScWalkU0, sRcWalksSliced - sScWalkS0, sRcWalkUs - sScWalkUs0); }

        static void ScReset() { SbReset(); sScQueue.Clear(); sScFirst.Clear(); sScDue.Clear(); sScTries.Clear(); sScRunning = 0; sScHold = false; sScLots = 0; }

        // save barrier settle pass (docs/412 §3.2.2b / §3.3, CloudedSaveBarrier.cs): complete mode pages every out lot in (the barrier
        // is frozen, so no page-out starts meanwhile); manifest mode pages nothing. Returns the lots paged in this pass.
        static int ScPageInAll(List<ulong> done)
        {
            if (!ScOn() || CbCount() <= 0) return 0;
            int n0 = done.Count;
            List<ulong> ids = new List<ulong>();
            for (int i = 0; i < CloudedIc.Count(); i++) { ulong id = CloudedIc.Id(i); if (!sCarry.ContainsKey(id)) ids.Add(id); }   // docs/1001: a lot carry took for this save stays out
            foreach (ulong id in ids)
            {
                try { if (CbIndex(id) >= 0 && CbPageIn(id, "savecomplete") && CbIndex(id) < 0) done.Add(id); }
                catch (Exception x) { ShortcutLog("clouded-savecomplete: pagein lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
            }
            if (n0 == 0) sScLots = ids.Count;
            sScLeft = Math.Max(0, CbCount() - sCarry.Count);
            return done.Count - n0;
        }

        // after EA wrote the save: queue the lots for re-cloud (game saves only)
        static void ScAfterSave(List<ulong> done, bool travel, uint result, double flushMs)
        {
            bool keep = Instantiator.kCloudedSliceSaveComplete;
            bool carry = keep && (sScQueue.Count > 0 || sScRunning != 0);
            if (!ScOn() || (sScLots == 0 && !carry)) return;
            sScPageMs = flushMs;   // page-in plus the check drain: what the save waited for
            sScSave = (travel ? "travel" : "game") + ":" + result;
            sScReclouded = sScRefused = 0;
            int[] sc = PatchCounters(); sc[kScStepMax] = sc[kScStepTotal] = sc[kScSteps] = sc[kScWalkRetry] = 0;
            List<ulong> next = keep ? SaveAllCore.Carry(sScQueue, done) : done;
            if (carry) sScLots = SaveAllCore.BatchLots(next, sScRunning != 0);
            if (travel || !RecloudOn() || !RcNative())
            {
                DiagLine(SaveAllCore.Line(sScLots, sScPageMs, travel ? "skip-travel" : "off", sScSave, sScLeft, 0, 0));
                return;
            }
            long first = 0; bool running = keep && sScFirst.TryGetValue(sScRunning, out first);   // ScStep still reads the running lot's answer
            sScQueue.Clear(); sScFirst.Clear(); sScDue.Clear(); sScTries.Clear();
            sScQueue.AddRange(next);
            if (running) sScFirst[sScRunning] = first;
            sScT0 = CbNowUs();
            sScWalkU0 = sRcWalksUnsliced; sScWalkS0 = sRcWalksSliced; sScWalkUs0 = sRcWalkUs;
            if (sScQueue.Count == 0 && !(keep && sScRunning != 0)) DiagLine(SaveAllCore.Line(sScLots, sScPageMs, "0.0", sScSave, sScLeft, 0, 0) + ScWalkTail());
            else CbEnsureTask();
        }

        // CbStep, before RcStep: hands the next lot to the re-cloud job when it is free; reads the answer of the last one
        static void ScStep()
        {
            if (sScRunning != 0)
            {
                ulong id = sScRunning;
                string op = "recloud:0x" + id.ToString("X16");
                if (sRcJob == op) return;
                sScRunning = 0;
                string ans = RcAnswerOf(op);
                long first; sScFirst.TryGetValue(id, out first);
                int tries; sScTries.TryGetValue(id, out tries);
                long now = CbNowUs();
                int a = Instantiator.kCloudedSliceSaveComplete ? SaveAllCore.AfterSliced(ans, tries, first, now) : SaveAllCore.After(ans, first, now);
                if (a == 2 && Instantiator.kCloudedSliceSaveComplete && SaveAllCore.Counted(ans, first, now)) { sScTries[id] = tries + 1; PatchCounters()[kScWalkRetry]++; sScFirst.Remove(id); }   // the next hand starts a new window
                if (a == 0) sScReclouded++; else if (a == 2) { sScQueue.Add(id); sScDue[id] = CbNowUs() + RecloudCore.RetryGapUs(CbNowUs() - first); }   // docs/370 §78.3: not every frame
                else { sScRefused++; DiagLine("clouded-savecomplete: stays in lot=0x" + id.ToString("X16") + ": " + ans); }
                if (sScQueue.Count == 0)
                    DiagLine(SaveAllCore.Line(sScLots, sScPageMs, ((CbNowUs() - sScT0) / 1000.0).ToString("F1"), sScSave, sScLeft, sScReclouded, sScRefused) + ScCostLine() + ScWalkTail());   // docs/1056 step 1: walks of the pass, appended
                return;
            }
            if (sScQueue.Count == 0 || sScHold || sRcJob != null || sSaveBarrier || SaveInProgress()) return;
            int at = sScQueue.FindIndex(x => { long due; return !sScDue.TryGetValue(x, out due) || due <= CbNowUs(); });
            if (at < 0) return;   // every queued lot waits for its retry gap
            ulong next = sScQueue[at];
            bool pending = false;
            foreach (CbCheck k in sCbChecks) if (k.Id == next) pending = true;
            if (pending) return;   // its page-in check finishes first (a forced or slow check)
            sScQueue.RemoveAt(at);
            if (LotManager.GetLot(next) == null) { sScRefused++; return; }
            if (!sScFirst.ContainsKey(next)) sScFirst[next] = CbNowUs();
            sScRunning = next;
            sScOp = "recloud:0x" + next.ToString("X16");
            RcHand("recloud:0x" + next.ToString("X16"), sScFirst[next]);   // AW33: the take-out wait counts from this lot's first try
        }

        // harness ops (CloudedBornCheck): savecomplete-hold / -go / -status
        static string ScHarness(string op)
        {
            if (op == "savecomplete-hold") { sScHold = true; return "clouded-savecomplete: hold"; }
            if (op == "savecomplete-go") { sScHold = false; CbEnsureTask(); return "clouded-savecomplete: go queued " + sScQueue.Count; }
            string r = "clouded-savecomplete: status on=" + (ScOn() ? 1 : 0) + " out=" + CbCount() + " lots=" + sScLots + " queued=" + sScQueue.Count
                + " running=" + (sScRunning != 0 ? 1 : 0) + " reclouded=" + sScReclouded + " refused=" + sScRefused + " hold=" + (sScHold ? 1 : 0)
                + " recloud-pending=" + RecloudPending() + ScCostLine();
            DiagLine(r);
            return r;
        }
    }
#endif
}
