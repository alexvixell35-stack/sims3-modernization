using System;
using System.Collections.Generic;
#if !SAVEBARRIER_TEST
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;
#endif

// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedSaveBarrier.cs --check "node tools/selftest/savebarrier/run.ts"
// mutant: ["gate never busy", "return sOwner != 0 && unchecked(now - sAt) <= kStaleMs;", "return false;"]
// mutant: ["a destroyed save blocks for good", "return sOwner != 0 && unchecked(now - sAt) <= kStaleMs;", "return sOwner != 0;"]
// mutant: ["a free gate is busy", "return sOwner != 0 && unchecked(", "return unchecked("]
// mutant: ["no refresh", "if (sOwner != 0) sAt = now;", ""]
// mutant: ["any save frees the gate", "if (sOwner == token) sOwner = 0;", "sOwner = 0;"]
// mutant: ["gate never left", "if (sOwner == token) sOwner = 0;", ""]
// mutant: ["reset keeps the gate", "public static void Reset() { sOwner = 0; }", "public static void Reset() { }"]
// mutant: ["travel waits without a ceiling", "return Busy(now) && unchecked(now - since) < kTravelWaitMs;", "return Busy(now);"]
// mutant: ["travel waits for nobody", "return Busy(now) && unchecked(now - since) < kTravelWaitMs;", "return unchecked(now - since) < kTravelWaitMs;"]
// mutant: ["inner normal save written", "ShortcutLog(l); DiagLine(l); return 11;", "ShortcutLog(l); DiagLine(l);"]
// mutant: ["gate left only without a throw", "finally { SaveGate.Leave(token); }", "finally { }"]
// mutant: ["settle pass does not refresh", "sSbPassN++; SbAlive();", "sSbPassN++;"]
// mutant: ["page-in does not refresh", "SbAlive(); if (!sSbPagedIn", "if (!sSbPagedIn"]
// mutant: ["world quit keeps the gate", "sSbWhy = null; SaveGate.Reset(); ThReset(); }", "sSbWhy = null; }"]
// mutant: ["the world load clears the refusals", "sSbWhy = null; SaveGate.Reset(); ThReset(); }", "sSbWhy = null; SgShortReset(); SaveGate.Reset(); ThReset(); }"]
namespace Ts3Fixes
{
    // docs/412 §3 (docs/370 §218): one save barrier in EA's two static save forwarders (LoadSaveManager.SaveGame / SaveTravel).
    // freeze (sSaveBarrier: every clouding step that can start a transition reads it) -> settle (bounded fixpoint: finish in-flight
    // transitions, page in per policy, drain checks, drain catch-up) -> snapshot (clock, manifest rows, defer list, re-cloud keep data,
    // save-complete list, all from the settled state) -> EA write -> commit (managed snapshot kept only for r == 0; native ClSavePost
    // writes its rows only for r == 0) -> thaw (game save: re-cloud queue, flag off; travel: frozen until World.OnWorldQuit).
    // Orders our own work only: no Sim, household or save field changes. Pure rules here (selftest tools/selftest/savebarrier).
    public static class SaveBarrierCore
    {
        public const int kMaxPasses = 4;   // a save is never blocked: past the cap the write goes ahead with a log line
        public delegate bool Pass();       // one settle pass; true = it did work (so the state may have moved: run again)

        // runs passes until one does nothing (fixpoint) or the cap; returns the passes run, settled = a pass did nothing
        public static int Settle(Pass pass, out bool settled)
        {
            settled = false;
            int n = 0;
            while (n < kMaxPasses)
            {
                n++;
                if (!pass()) { settled = true; break; }
            }
            return n;
        }

        public delegate void Act();
        public delegate uint Write();

        // the whole barrier order in one place (the game side passes its steps, the selftest a model world): freeze, settle to a
        // fixpoint (cap kMaxPasses), snapshot from the settled state, EA's write, rollback of the snapshot unless the write worked,
        // thaw (game saves only). A throw in the write still rolls back and thaws.
        public static uint Run(bool travel, Act freeze, Pass pass, Act notSettled, Act snapshot, Write write, Act rollback, Act thaw, out int passes, out bool settled)
        {
            freeze();
            passes = Settle(pass, out settled);
            if (!settled) notSettled();
            snapshot();
            uint r = 1;
            try { r = write(); }
            finally
            {
                if (!Commit(r)) rollback();
                if (ThawAfterWrite(travel)) thaw();
            }
            return r;
        }

        // 3.3 policy: which out lot pages in during settle. F (deferred save-load lot) always; a changed re-clouded page always
        // (re-cloud D3); born and re-clouded lots in save-complete mode only (kCloudedSaveComplete), else they stay out as rows
        public static bool PageIn(bool complete, bool deferred, bool born, bool reclouded, bool changed)
        {
            return deferred || (reclouded && changed) || (complete && (born || reclouded));
        }

        // 3.2.5: the managed snapshot is kept only when EA's write worked (native ClSavePost has the same rule)
        public static bool Commit(uint result) { return result == 0; }

        // 3.2.5: a game save thaws after the write; a travel save stays frozen until World.OnWorldQuit
        public static bool ThawAfterWrite(bool travel) { return !travel; }

        public static string Line(string kind, int passes, bool settled, double ms, int paged, int net, uint result)
        {
            return "save-barrier: passes=" + passes + " ms=" + ms.ToString("F1") + " paged=" + paged + " kind=" + kind
                + (settled ? "" : " not-settled") + (net > 0 ? " net=" + net : "") + " r=" + result;
        }
    }

    // One save at a time: the settle waits with frames, so another task can start a save inside it. The running save stamps the gate;
    // a stamp older than kStaleMs is free, a destroyed task may never run its finally.
    public static class SaveGate
    {
        public const int kStaleMs = 60000, kTravelWaitMs = 30000;
        static int sAt, sOwner, sSeq;   // sOwner 0 = free
        public static bool Busy(int now) { return sOwner != 0 && unchecked(now - sAt) <= kStaleMs; }
        public static int Enter(int now) { sAt = now; sOwner = ++sSeq; return sOwner; }
        public static void Alive(int now) { if (sOwner != 0) sAt = now; }
        public static void Leave(int token) { if (sOwner == token) sOwner = 0; }   // not the gate of a save that went ahead
        public static void Reset() { sOwner = 0; }
        // EA ignores a travel save's result, so it waits for the running save and then goes ahead
        public static bool Wait(int now, int since) { return Busy(now) && unchecked(now - since) < kTravelWaitMs; }
    }

#if !SAVEBARRIER_TEST
    public static partial class Fixes
    {
        static bool sSaveBarrier;   // the one freeze flag (docs/412 §3.2.1); only this read is on the per-frame path
        static bool sSbTravel;      // a travel save froze: stays until World.OnWorldQuit (ScReset)
        static string sSbWhy;
        static int sSbPassN;

        // the save guard's words to the player (CloudedSaveGuard.cs: why a save is refused, what a save writes as it is); a closed world shows none
        static void SgNotice(string text)
        {
            DiagLine("save-guard: notice: " + text);
            try { Sims3.UI.StyledNotification.Show(new Sims3.UI.StyledNotification.Format(text, Sims3.UI.StyledNotification.NotificationStyle.kSystemMessage)); }
            catch (Exception x) { ShortcutLog("save-guard: notice threw " + x.GetType().Name); }
        }

        // docs/1001 §9, report only: lots paged in by this save (id -> why) and the Sim count before > after the settle
        static readonly Dictionary<ulong, string> sSbPagedIn = new Dictionary<ulong, string>();
        static void SbPagedNote(ulong id, string why)
        {
            SbAlive(); if (!sSbPagedIn.ContainsKey(id)) sSbPagedIn[id] = why + CarryWhyOf(id);
            if (sCarry.Remove(id))   // docs/1001: live now, so EA writes it (native: no longer in the set); never expected, the queues forbid this line
            {
                string l = "clouded carry: carried lot paged in lot=0x" + id.ToString("X16") + " why=" + why;
                ShortcutLog(l); DiagLine(l);
            }
        }
        static int SbSims() { try { return Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>().Length; } catch (Exception) { return -1; } }

        static void SaveFreeze(string why) { if (!sSaveBarrier) sSbWhy = why; sSaveBarrier = true; }
        static void SaveThaw() { if (!sSbTravel) sSaveBarrier = false; }   // DisposeSaveHook tail: a cancelled save (G3 gate) thaws too
        static void SbReset() { sSaveBarrier = false; sSbTravel = false; sSbWhy = null; SaveGate.Reset(); ThReset(); }
        static void SbAlive() { SaveGate.Alive(System.Environment.TickCount); }
        static bool SbBusy() { return SaveGate.Busy(System.Environment.TickCount); }

        // native ClSavePre's nets (ClSlFlush / ClOutAbortImpl) count their fires; the barrier reads the count around the write
        static int SbNet() { try { return CloudedIc.Version() >= 3 ? (int)CloudedIc.PageInCost(100) : 0; } catch (Exception) { return 0; } }

        static uint SbRun(bool travel, string kind, SaveBarrierCore.Write write)
        {
            int t0 = System.Environment.TickCount;
            bool move = kind == CloudedSaveGuardCore.kMove && ThOn();
            CloudedSaveGuardCore.MoveCancels = move;
            sThMoveCancel = false;
            if (move && !ThTry(kind)) { sThMoveCancel = true; return 11; }   // EA shows its save error, MoveHook stops the move
            if (SbBusy() && !CloudedSaveGuardCore.Ignored(travel, kind))
            {   // 11 = eLoadSaveErrorCode.kPreSaveCallbackFailure, as the guard's refusal: EA keeps the old file
                string l = "save-barrier: refused, another save is still running kind=" + kind;
                ShortcutLog(l); DiagLine(l); return 11;
            }
            if (SbBusy())
            {
                while (SaveGate.Wait(System.Environment.TickCount, t0)) { try { Simulator.Sleep(0); } catch (Exception) { break; } }   // not in a task: the other save cannot go on
                string l = "save-barrier: travel save waited for another save ms=" + unchecked(System.Environment.TickCount - t0) + " still-running=" + (SbBusy() ? 1 : 0);
                ShortcutLog(l); DiagLine(l);
            }
            int token = SaveGate.Enter(System.Environment.TickCount);
            sThMoveCancel = move;   // stays when the save throws
            try { uint r = SbRunRedo(travel, kind, write); sThMoveCancel = move && r != 0; return r; }
            finally { SaveGate.Leave(token); }
        }

        // docs/1001 §5: EA copies its working file over the old save only after a full success, so a save that failed with carried lots
        // is written again at once with every lot paged in; the player sees EA's error only if that fails too
        static uint SbRunRedo(bool travel, string kind, SaveBarrierCore.Write write)
        {
            int carried;
            uint r = SbRunOnce(travel, kind, write, out carried);
            if (!CloudedCarryCore.Redo(travel, carried, r)) return r;
            string l = "clouded carry: save failed r=" + r + " carried=" + carried + ", writing it again with every lot paged in";
            ShortcutLog(l); DiagLine(l);
            sCarryRedo = true;
            try
            {
                uint first = r;
                r = SbRunOnce(travel, kind, delegate { return CloudedCarryCore.RedoWrite(CslDeferCount()) ? write() : first; }, out carried);
            }
            finally { sCarryRedo = false; }
            l = "clouded carry: save written again r=" + r;
            ShortcutLog(l); DiagLine(l);
            return r;
        }

        static uint SbRunOnce(bool travel, string kind, SaveBarrierCore.Write write, out int carried)
        {
            carried = 0;
            long t0 = CbNowUs();
            double ms = 0;
            // first: every NPC we made Sim-less has a Sim in the file (DesimSave.cs); refused = EA's generic save error, nothing written
            SaveFreeze(kind);
            sSgMove = !travel && CloudedSaveGuardCore.Written(travel, kind);
            string noSim = null;
            try { noSim = DsBeforeSave(travel, kind); } catch (Exception x) { noSim = "?"; ShortcutLog("desimsave: threw " + x.GetType().Name + ": " + x.Message); }
            if (noSim != null && DsRefuse(travel || sSgMove || kind == CloudedSaveGuardCore.kHold, noSim)) { DvClear(); SaveThaw(); return (uint)Sims3.SimIFace.LoadSaveManager.eLoadSaveErrorCode.kOtherError; }
            List<ulong> paged = new List<ulong>();
            // rollback data: an EA write that failed keeps the last good save's re-cloud keep data
            Dictionary<ulong, List<string>> rcSaved = new Dictionary<ulong, List<string>>(sRcSaved), rcPose = new Dictionary<ulong, List<string>>(sRcSavedPose);
            ulong rcGuid = sRcSavedGuid;
            sSgSaved = rcSaved;   // RcSaveBegin clears the live one before the guard needs it
            bool settled = true;
            int passes = 0, net0 = 0, sims0 = SbSims(), sims1 = -1;
            bool notSettled = false;
            // merge 1212: the lane's refusal (docs/370 §10.2): a normal save with a deferred lot still out is not written (11 =
            // eLoadSaveErrorCode.kPreSaveCallbackFailure, EA keeps the old file); the barrier's rollback restores the keep data
            SaveBarrierCore.Write ea = write;
            write = delegate { if (CbLive() && (CslSaveRefuse(travel, kind, notSettled) | SgRefuse(travel, kind))) return 11; return SgKeepWrite(travel, kind, delegate { return ea(); }); };
            uint r = 1;
            sSbPagedIn.Clear();
            try { if (CloudedIc.Version() >= 14) CloudedIc.Carry(10, 0, 0); } catch (Exception) { }   // [UserDiag] SaveMemPeakMs
            try
            {
                r = SaveBarrierCore.Run(travel,
                    delegate { SaveFreeze(kind); if (travel) sSbTravel = true; sSbPassN = 0; if (CbLive()) { RcSaveBegin(); SmmSave(travel); SgBegin(); } },
                    delegate
                    {
                        if (!CbLive()) return false;
                        try { return SbPass(travel, paged); }
                        catch (Exception x) { ShortcutLog("save-barrier: settle threw " + x.GetType().Name + ": " + x.Message); return !sSgOff; }   // run again (capped); the write's refusal decides
                    },
                    delegate { notSettled = true; SbNotSettled(sSbPassN); },
                    delegate { ms = (CbNowUs() - t0) / 1000.0; sims1 = SbSims(); SmmCost(0, null); SbSnapshot(travel, kind, paged); net0 = SbNet(); },
                    delegate { return DvRecheck() ? write() : (uint)Sims3.SimIFace.LoadSaveManager.eLoadSaveErrorCode.kOtherError; },
                    delegate
                    {
                        CbSnapClear();   // the reload takes the row path
                        sRcSaved.Clear(); sRcSavedPose.Clear();
                        foreach (KeyValuePair<ulong, List<string>> e in rcSaved) sRcSaved[e.Key] = e.Value;
                        foreach (KeyValuePair<ulong, List<string>> e in rcPose) sRcSavedPose[e.Key] = e.Value;
                        sRcSavedGuid = rcGuid;
                    },
                    SaveThaw, out passes, out settled);
            }
            finally
            {
                try { DvClear(); } catch (Exception x) { ShortcutLog("directsave: clear threw " + x.GetType().Name); }   // DvTick tries again
                int net = SbNet() - net0;
                if (net > 0) { string l = "save-barrier: native net fired n=" + net + " (a barrier bug: the settle left a slice or page-out open)"; ShortcutLog(l); DiagLine(l); }
                DiagLine(SaveBarrierCore.Line(kind, passes, settled, ms, paged.Count, net, r));
                try { CslAlarmRepark(); } catch (Exception) { }   // docs/418 §4.1: parked again after the write
                string lots = "";
                foreach (KeyValuePair<ulong, string> e in sSbPagedIn) { if (lots.Length > 600) { lots += " ..."; break; } lots += " 0x" + e.Key.ToString("X16") + ":" + e.Value.Replace(' ', '-'); }
                DiagLine("save-report: kind=" + kind + " carried=" + sCarry.Count + " pagedin=" + sSbPagedIn.Count + " sims=" + sims0 + ">" + sims1 + " r=" + r + lots);
                try { ScAfterSave(paged, travel, r, ms); } catch (Exception) { }   // complete mode: re-cloud queue (game saves only)
                carried = sCarry.Count;
                if (sCarry.Count > 0) DiagLine("clouded carry: saved lots=" + sCarry.Count + " r=" + r);
                CarryReset();   // docs/1001: carry marks live for one save
            }
            return r;
        }

        // one settle pass (docs/412 §3.2.2); true when it did any work
        static bool SbPass(bool travel, List<ulong> paged)
        {
            int work = 0;
            sSbPassN++; SbAlive();
            // a. in-flight transitions: a half-dropped re-cloud lot (§114) and a sliced page-in (docs/384 §6)
            if (sFpoIt != null || sRcSlice != null) { work++; RcSliceFlushAny(travel ? "travel" : "save"); }
            if (sSpiFlight != 0 || sSpiLoading.Count > 0) { work++; SpiFlushAll(travel ? "travel" : "save"); }
            // b. page-ins per policy: deferred lots, changed re-clouded pages (keep rows for the rest), save-complete lots
            work += CslPageInDeferred(travel ? "travel save" : "save");
            work += RecloudSavePageIn();
            work += ScPageInAll(paged);
            // c. checks (replay, twins, data-object sweep, late kills, kept spawns), d. catch-up runs
            work += CbSaveFlush(travel, sSbPassN == 1);
            if (sCxJobs.Count > 0) { work += sCxJobs.Count; CxDrainAll(travel ? "travel" : "save"); }
            // d. every lot still out, for whatever reason its page-in was refused; never settled while one is
            work += SgRetry(travel, paged);
            return work > 0 || (!sSgOff && SgOut().Count > 0);
        }

        static void SbNotSettled(int passes)
        {
            int left = Math.Max(0, CslDeferCount() - sCarry.Count);   // docs/1001: carried lots stay out on purpose
            CarryRefuseCheck();
            string l = "save-barrier: not settled passes=" + passes + " left=checks:" + sCbChecks.Count + ",deferred:" + left + ",catchup:" + sCxJobs.Count
                + ",slice:" + (sRcSlice != null || sSpiFlight != 0 ? 1 : 0) + " (the save guard decides: a lot that is out, half in or half dropped refuses a normal save)";
            if (left > 0) PatchCounters()[6077]++;   // deferred lots left at a save (was CslBeforeSave's error)
            ShortcutLog(l); DiagLine(l);
        }

        // 3.2.3: every row from the same settled state, right before the write; staged, written by native ClSavePost on r == 0
        static void SbSnapshot(bool travel, string kind, List<ulong> paged)
        {
            try { CslAlarmBackRaw(true, travel ? "travel save" : "save"); } catch (Exception) { }   // docs/418 §4.1: never written parked
            try { if (CbLive()) CbClock(); } catch (Exception) { }   // b2 1208: the manifest is named by the clock of this write
            if (!travel) { try { if (CbLive()) CbSaveSnapTake(); } catch (Exception) { } }   // §82 snapshot (travel keeps the row path)
            CslStageStep(kind);   // §212: the defer list after every page-in
            // complete mode: changed re-clouded lots paged in by D3 re-cloud after the save too (RcOut's rules still decide)
            if (ScOn()) foreach (ulong id in sRcSaved.Keys) if (!paged.Contains(id) && CbIndex(id) < 0 && LotManager.GetLot(id) != null) paged.Add(id);
        }
    }
#endif
}
