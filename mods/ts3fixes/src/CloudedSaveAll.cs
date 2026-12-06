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

        // what to do with one lot after its re-cloud op answered: 0 re-clouded, 1 stays in (refused or failed), 2 try again later
        public static int After(string answer, long firstUs, long nowUs)
        {
            if (answer == null) return 1;
            if (answer.Contains("recloud out lot=") && !answer.Contains("FAIL")) return 0;
            if (answer.Contains("(retry)") && nowUs - firstUs < kRetryUs) return 2;
            return 1;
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
        static bool ScOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedSaveComplete; }

        static readonly List<ulong> sScQueue = new List<ulong>();
        static readonly Dictionary<ulong, long> sScFirst = new Dictionary<ulong, long>(), sScDue = new Dictionary<ulong, long>();
        static ulong sScRunning;
        static bool sScHold;   // harness savecomplete-hold: the re-cloud waits so a step can read the in state after the save
        static int sScLots, sScReclouded, sScRefused, sScLeft;
        static double sScPageMs;
        static string sScSave;
        static long sScT0;

        static void ScReset() { sScQueue.Clear(); sScFirst.Clear(); sScDue.Clear(); sScRunning = 0; sScHold = false; sScLots = 0; }

        // CbSaveFlush, first: page every out lot in. Normal saves then drain the checks (CbSaveFlush), travel saves force them.
        static List<ulong> ScPageInAll()
        {
            List<ulong> done = new List<ulong>();
            if (!ScOn() || CbCount() <= 0) return done;
            long t0 = CbNowUs();
            List<ulong> ids = new List<ulong>();
            for (int i = 0; i < CloudedNative.Count(); i++) ids.Add(CloudedNative.Id(i));
            bool rcSaving = sRcSaving;
            sRcSaving = true;   // no page-out while the save window is open (RcStep waits)
            try
            {
                foreach (ulong id in ids)
                {
                    try { if (CbIndex(id) >= 0 && CbPageIn(id, "savecomplete") && CbIndex(id) < 0) done.Add(id); }
                    catch (Exception x) { ShortcutLog("clouded-savecomplete: pagein lot=0x" + id.ToString("X16") + " threw " + x.GetType().Name); }
                }
            }
            finally { sRcSaving = rcSaving; }
            // re-cloud D3 (RecloudSavePageIn, OptionsModel.SaveGame, earlier in this save) paged the changed re-clouded lots in: they
            // re-cloud after the save too. shortcut: an sRcSaved entry from an older switch-off save re-clouds as well (RcOut's rules
            // still decide), harmless; track D3's own list if that ever matters.
            foreach (ulong id in sRcSaved.Keys) if (!done.Contains(id) && CbIndex(id) < 0 && LotManager.GetLot(id) != null) done.Add(id);
            sScLots = ids.Count; sScLeft = CbCount(); sScPageMs = (CbNowUs() - t0) / 1000.0;
            return done;
        }

        // after EA wrote the save: queue the lots for re-cloud (game saves only)
        static void ScAfterSave(List<ulong> done, bool travel, uint result, double flushMs)
        {
            if (!ScOn() || sScLots == 0) return;
            sScPageMs = flushMs;   // page-in plus the check drain: what the save waited for
            sScSave = (travel ? "travel" : "game") + ":" + result;
            sScReclouded = sScRefused = 0;
            if (travel || !RecloudOn() || !RcNative())
            {
                DiagLine(SaveAllCore.Line(sScLots, sScPageMs, travel ? "skip-travel" : "off", sScSave, sScLeft, 0, 0));
                return;
            }
            sScQueue.Clear(); sScFirst.Clear(); sScDue.Clear();
            sScQueue.AddRange(done);
            sScT0 = CbNowUs();
            if (sScQueue.Count == 0) DiagLine(SaveAllCore.Line(sScLots, sScPageMs, "0.0", sScSave, sScLeft, 0, 0));
            else CbEnsureTask();
        }

        // CbStep, before RcStep: hands the next lot to the re-cloud job when it is free; reads the answer of the last one
        static void ScStep()
        {
            if (sScRunning != 0)
            {
                if (sRcJob != null) return;
                ulong id = sScRunning; sScRunning = 0;
                long first; sScFirst.TryGetValue(id, out first);
                int a = SaveAllCore.After(sRcJobAnswer, first, CbNowUs());
                if (a == 0) sScReclouded++; else if (a == 2) { sScQueue.Add(id); sScDue[id] = CbNowUs() + RecloudCore.RetryGapUs(CbNowUs() - first); }   // docs/370 §78.3: not every frame else { sScRefused++; DiagLine("clouded-savecomplete: stays in lot=0x" + id.ToString("X16") + ": " + sRcJobAnswer); }
                if (sScQueue.Count == 0)
                    DiagLine(SaveAllCore.Line(sScLots, sScPageMs, ((CbNowUs() - sScT0) / 1000.0).ToString("F1"), sScSave, sScLeft, sScReclouded, sScRefused));
                return;
            }
            if (sScQueue.Count == 0 || sScHold || sRcJob != null || sRcSaving || sCbSaving || SaveInProgress()) return;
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
            sRcJob = "recloud:0x" + next.ToString("X16"); sRcJobAnswer = null;
        }

        // harness ops (CloudedBornCheck): savecomplete-hold / -go / -status
        static string ScHarness(string op)
        {
            if (op == "savecomplete-hold") { sScHold = true; return "clouded-savecomplete: hold"; }
            if (op == "savecomplete-go") { sScHold = false; CbEnsureTask(); return "clouded-savecomplete: go queued " + sScQueue.Count; }
            string r = "clouded-savecomplete: status on=" + (ScOn() ? 1 : 0) + " out=" + CbCount() + " lots=" + sScLots + " queued=" + sScQueue.Count
                + " running=" + (sScRunning != 0 ? 1 : 0) + " reclouded=" + sScReclouded + " refused=" + sScRefused + " hold=" + (sScHold ? 1 : 0)
                + " recloud-pending=" + RecloudPending();
            DiagLine(r);
            return r;
        }
    }
#endif
}
