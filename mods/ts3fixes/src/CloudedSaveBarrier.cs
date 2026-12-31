using System;
using System.Collections.Generic;
#if !SAVEBARRIER_TEST
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Visa;
using Sims3.SimIFace;
#endif

// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedSaveBarrier.cs --check "node tools/selftest/savebarrier/run.ts"
// mutant: ["freeze outside the try", "settled = false;\n            uint r = 1;", "settled = false;\n            uint r = 1; freeze(); freeze = delegate { };"]
// mutant: ["gate never busy", "return sIn.Count > 0 && unchecked(now - sAt) <= kStaleMs;", "return false;"]
// mutant: ["a destroyed save blocks for good", "return sIn.Count > 0 && unchecked(now - sAt) <= kStaleMs;", "return sIn.Count > 0;"]
// mutant: ["a free gate is busy", "return sIn.Count > 0 && unchecked(", "return unchecked("]
// mutant: ["no refresh", "if (sIn.Count > 0) sAt = now;", ""]
// mutant: ["any save frees the gate", "for (int i = sIn.Count - 1; i >= 0; i--) if (sIn[i].Token == token) sIn.RemoveAt(i);", "sIn.Clear();"]
// mutant: ["gate never left", "for (int i = sIn.Count - 1; i >= 0; i--) if (sIn[i].Token == token) sIn.RemoveAt(i);", ""]
// mutant: ["reset keeps the gate", "public static void Reset() { sIn.Clear(); }", "public static void Reset() { }"]
// mutant: ["the sweep count does not restart when an upload ends", " || up != sSbUpload", ""]
// mutant: ["a running upload has no 10 min ceiling", "(up ? SaveGate.kUploadMs : SaveGate.kStaleMs)) return;", "(up ? int.MaxValue : SaveGate.kStaleMs)) return;"]
// mutant: ["travel waits without a ceiling", "return Busy(now) && unchecked(now - since) < kTravelWaitMs;", "return Busy(now);"]
// mutant: ["travel waits for nobody", "return Busy(now) && unchecked(now - since) < kTravelWaitMs;", "return unchecked(now - since) < kTravelWaitMs;"]
// mutant: ["inner normal save written", "if (SbBusy() && !mustWrite)", "if (false)"]
// mutant: ["gate left only without a throw", "{\n                SaveGate.Leave(token);", "{\n                if (done) SaveGate.Leave(token);"]
// mutant: ["settle pass does not refresh", "sSbPassN++; SbAlive();", "sSbPassN++;"]
// mutant: ["page-in does not refresh", "SbAlive(); if (!sSbPagedIn", "if (!sSbPagedIn"]
// mutant: ["world quit keeps the gate", "sSbWhy = null; SaveGate.Reset(); ThReset(); }", "sSbWhy = null; }"]
// mutant: ["a sweep over two dead saves never thaws", "SaveGate.Reset(); SaveThaw(); sSbSwept++;", "SaveThaw(); sSbSwept++;"]
// mutant: ["the world load clears the refusals", "sSbWhy = null; SaveGate.Reset(); ThReset(); }", "sSbWhy = null; SgShortReset(); SaveGate.Reset(); ThReset(); }"]
// mutant: ["a swept trip keeps the short wait", "CloudedCore.TripWait = false;   // the trip that froze", "// the trip that froze"]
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
        // thaw (game saves only). A throw in any step, a half-done freeze too, still rolls back and thaws.
        public static uint Run(bool travel, Act freeze, Pass pass, Act notSettled, Act snapshot, Write write, Act rollback, Act thaw, out int passes, out bool settled)
        {
            passes = 0;
            settled = false;
            uint r = 1;
            try
            {
                freeze();
                passes = Settle(pass, out settled);
                if (!settled) notSettled();
                snapshot();
                r = write();
            }
            finally
            {
                if (!Commit(r)) rollback();
                if (ThawAfterWrite(travel)) thaw();
            }
            return r;
        }

        // 3.3 policy: which out lot pages in during settle. F (deferred save-load lot) always; a changed re-clouded page always
        // (re-cloud D3); born and re-clouded lots in save-complete mode only (ScOn: clouding on and kCloudedSaveComplete or kCloudedNoEmptyLot), else they stay out as rows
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
        public const int kStaleMs = 60000, kTravelWaitMs = 30000, kUploadMs = 600000;
        sealed class In { public int Token; public string Name; public bool Gone; }
        static readonly System.Collections.Generic.List<In> sIn = new System.Collections.Generic.List<In>();   // every save entered and not left, newest last (full name: tests cut this class out)
        static int sAt, sSeq;
        public static bool Busy(int now) { return sIn.Count > 0 && unchecked(now - sAt) <= kStaleMs; }
        // each save's file name and "that file is gone": a save that goes over others hands each its own back
        public static string Name { get { return sIn.Count == 0 ? null : sIn[sIn.Count - 1].Name; } }
        public static bool Gone { get { return sIn.Count > 0 && sIn[sIn.Count - 1].Gone; } }
        public static int Last { get { return sSeq; } }   // the newest save's token: not mine = one came in after me
        public static int Enter(int now, string name = null, bool gone = false)
        {
            if (!Busy(now)) sIn.Clear();
            sAt = now; In i = new In(); i.Token = ++sSeq; i.Name = name; i.Gone = gone; sIn.Add(i); return sSeq;
        }
        public static void Alive(int now) { if (sIn.Count > 0) sAt = now; }
        public static void Leave(int token) { for (int i = sIn.Count - 1; i >= 0; i--) if (sIn[i].Token == token) sIn.RemoveAt(i); }
        public static bool Shared() { return sIn.Count > 1; }   // two or more saves are in: none thaws or drops shared state under another
        public static void Reset() { sIn.Clear(); }
        static int sOkToken; static string sOkName;   // the newest save that went through, and its file
        public static void Saved(int token, string name) { if (token > sOkToken) { sOkToken = token; sOkName = name; } }
        // mutant: ["an older save covers a newer one", "sOkToken > token &&", ""]
        // mutant: ["a save of another file covers this one", "&& string.Equals(sOkName, name, System.StringComparison.OrdinalIgnoreCase)", ""]
        public static bool Covered(int token, string name) { return sOkToken > token && name != null && string.Equals(sOkName, name, System.StringComparison.OrdinalIgnoreCase); }
        public static bool Held() { return sIn.Count > 0; }   // entered and never left, stale or not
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
        // Show returns null, without throwing, while the tutorial runs or with no notification manager
        static bool SgShow(string text)
        {
            DiagLine("save-guard: notice: " + text);
            try { return Sims3.UI.StyledNotification.Show(new Sims3.UI.StyledNotification.Format(text, Sims3.UI.StyledNotification.NotificationStyle.kSystemMessage)) != null; }
            catch (Exception x) { ShortcutLog("save-guard: notice threw " + x.GetType().Name); return false; }
        }

        // docs/1001 §9, report only: lots paged in by this save (id -> why) and the Sim count before > after the settle
        static Dictionary<ulong, string> sSbPagedIn { get { return SaveRun.Cur.sSbPagedIn; } set { SaveRun.Cur.sSbPagedIn = value; } }
        // The frame that sleeps may be a Sim's and get saved: an int only, never a struct of ours (docs/51 I-873-2).
        static void SaveSleep(uint ticks) { int y = SaveRun.Yield(); try { Simulator.Sleep(ticks); } finally { SaveRun.Back(y); } }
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

        static void SaveFreeze(string why) { QsrSaveStarts(); if (!sSaveBarrier) sSbWhy = why; sSaveBarrier = true; sSbDead = false; }
        static void SaveThaw() { if (!sSbTravel && !SaveGate.Shared()) sSaveBarrier = false; }   // DisposeSaveHook tail: a cancelled save (G3 gate) thaws too
        static void SbReset() { SbRestore(); sSbGone.Clear(); sFsDeferred = false; SbOweDrop(); sSbNoteSeen = false; sSaveBarrier = false; sSbTravel = false; sSbDead = false; sSbWhy = null; SaveGate.Reset(); ThReset(); }
        static void SbAlive() { SaveGate.Alive(System.Environment.TickCount); }
        static bool SbBusy() { return SaveGate.Busy(System.Environment.TickCount); }
        static bool SbSaveOff() { try { string why; return Sims3.Gameplay.Gameflow.Singleton.IsSaveDisabled(out why); } catch (Exception) { return false; } }

        const string kSbOwedNotice = "A trip started before your game could be saved. It is saved as soon as saving is possible again.";
        // name = the file the request was made for, null = not known: never written, told
        static void SbOwe(string kind, string name)
        {
            string l = "save-barrier: held back by a trip, " + (name == null ? "no name, lost" : "owed") + " kind=" + kind;
            ShortcutLog(l); DiagLine(l);
            // mutant: ["a save with no known file is owed", "if (name == null) { sSbLost = true; return; }", ""]
            if (name == null) { sSbLost = true; return; }
            SbAdd(name, false, true);
            SgNotice(kSbOwedNotice);
        }

        // the player's own save name, also while the worker has a queued one in SaveName
        // mutant: ["a request takes the worker's temporary name", "(SbLent() ? sSbReal : null) ?? Sims3", "Sims3"]
        static string SbAsked() { try { return CloudedSaveGuardCore.File((SbLent() ? sSbReal : null) ?? Sims3.UI.Responder.Instance.OptionsModel.SaveName); } catch (Exception) { return null; } }

        // the file EA's SaveGameSynchronous would write now; asked once, before the request's first yield
        // mutant: ["a plain save goes to SaveName, not to the loaded save", "if (!useSaveName)", "if (false)"]
        static string SbTarget(bool useSaveName)
        {
            string id = null;
            if (!useSaveName) try { using (LoadSaveFileInfo info = LoadSaveManager.GetCurrentSaveGameInfo()) id = info != null ? info.ID : null; } catch (Exception) { }
            return CloudedSaveGuardCore.File(id) ?? SbAsked();
        }

        // a save that was waiting its turn was destroyed. By a trip: the request is kept under the name it had when the wait began
        // mutant: ["a trip that destroys a waiting save loses it", "SbOwe(kind, want);", ""]
        static void SbDestroyed(string kind, string want)
        {
            if (CloudedSaveGuardCore.Ignored(false, kind)) return;
            if (TravelUtil.PlayerMadeTravelRequest || GameStates.WorldMoveRequested || GameStates.IsTravelling) { SbOwe(kind, want); return; }
            // a quit or load: it cannot be written any more, so it is told, now and in the next world
            bool seen = sSbNoteSeen;   // destroyed after the world quit's reset, the next world must still look
            // mutant: ["a waiting save destroyed by a quit or load is silent", "if (!SbNoteWrite(want)) sSbLost = true;", ""]
            if (!SbNoteWrite(want)) sSbLost = true;
            sSbNoteSeen = seen;
            SgNotice(kSbLaterLost);
        }

        // world quit and load: the open requests stay through a trip and our own reload, they never reach another town
        static void SbOweDrop()
        {
            if (sSbOwnLoad || GameStates.IsTravelling) return;
            // another save must not get this one's words; the lost-save ones name no save and stay, as does the note file
            // mutant: ["queued words reach another save", "sSgUnshown.RemoveAll(t => t != kSbLaterLost);", ""]
            sSgUnshown.RemoveAll(t => t != kSbLaterLost);
            if (sSbList.Count > 0) SbDropAll();
        }
        // mutant: ["an owed save reaches the next town", "if (!SbNoteWrite(r.Name)) sSbLost = true;", ""]
        static void SbDropAll()
        {
            foreach (SbReq r in sSbList) if (!SbNoteWrite(r.Name)) sSbLost = true;   // told in the next world: a closed one shows nothing
            sSbList.Clear(); sSbNow = null; sSbTask = ObjectGuid.InvalidObjectGuid;
        }

        // a notice the game did not show waits here, so no caller's "told" flag loses it; asked again every kSgRetryMs, also after a world change
        const int kSgRetryMs = 5000;
        static readonly List<string> sSgUnshown = new List<string>();
        static readonly List<string> sSbNoteShown = new List<string>();   // of a note not yet told whole
        static bool sSgFailed; static int sSgFailedAt;
        static bool SgFailed() { sSgFailed = true; sSgFailedAt = System.Environment.TickCount; return false; }
        static bool SgNotice(string text)
        {
            if (SgShow(text)) return true;
            if (!sSgUnshown.Contains(text)) sSgUnshown.Add(text);
            return SgFailed();
        }
        // the note file keeps its own text until every line of it is shown: not queued, or it would be told twice
        static bool SbNoteSay(string text)
        {
            if (sSbNoteShown.Contains(text)) return true;
            if (!SgShow(text)) return SgFailed();
            sSbNoteShown.Add(text); return true;
        }

        // a warning drawn over a closing world is not seen: the save's name waits in ts3native\save-lost.txt (native Carry op 24:
        // lo 0 = one char, a newline adds the line; 1 = load, its length; 2 = char hi; 3 = delete) and is told once in the next world
        const int kSbNoteOp = 24;
        const int kSbNoteLong = 1024;   // a note file this long is rewritten, not added to
        const string kSbNoted = "A save did not happen before the game closed: ";
        static bool sSbNoteSeen;   // looked in this world, or written by it: a closing world never takes its own note

        // mutant: ["the closing world takes its own note", "sSbNoteSeen = true;   // ours", ""]
        static bool SbNoteWrite(string name)
        {
            try
            {
                foreach (char c in (name ?? "") + "\n") if (CloudedIc.Carry(kSbNoteOp, 0, c) < 1) return false;
                sSbNoteSeen = true;   // ours
                return true;
            }
            catch (Exception) { return false; }
        }

        // docs/1071: a replaced save is the line "*name" until a save of that name is written ("/name" = written, it cancels every
        // "*name" before it; no file name has either character)
        static List<string> SbNoteLive(string read)
        {
            if (read.EndsWith("\n")) read = read.Substring(0, read.Length - 1);   // an empty line left is a save with no name
            List<string> live = new List<string>();
            foreach (string line in read.Split('\n'))
                if (line.StartsWith("/")) live.RemoveAll(delegate(string l) { return SbNoteMarks(l, line.Substring(1)); });
                else live.Add(line);
            return live;
        }
        static bool SbNoteMarks(string line, string name) { return string.Equals(line, "*" + name, StringComparison.OrdinalIgnoreCase); }

        // A save of this name was written: its marks go. Alone, the file is deleted. Beside other notes it is cancelled by an added
        // line; only a long file is rewritten, so none is lost in normal use
        // shortcut: the native has no atomic rewrite, a crash between its delete and appends loses the other notes; a native op would end that
        // mutant: ["a written save keeps its note", "if (others.Count == 0) Cloud", "if (others.Count < 0) Cloud"]
        // mutant: ["a written save deletes an earlier note", "if (others.Count == 0)", "if (true)"]
        // mutant: ["a long note file is never shortened", "n >= kSbNoteLong / 2 && ", "false && "]
        static void SbNoteUnmark(string name)
        {
            try
            {
                int n = CloudedIc.Carry(kSbNoteOp, 1, 0);
                if (n <= 0) return;
                System.Text.StringBuilder all = new System.Text.StringBuilder();
                for (int i = 0; i < n; i++) all.Append((char)CloudedIc.Carry(kSbNoteOp, 2, (uint)i));
                string read = all.ToString();
                List<string> others = SbNoteLive(read);
                if (others.RemoveAll(delegate(string l) { return SbNoteMarks(l, name); }) == 0) return;
                if (others.Count == 0) CloudedIc.Carry(kSbNoteOp, 3, 0);
                else if (n >= kSbNoteLong / 2 && CloudedIc.Carry(kSbNoteOp, 3, 0) == 1)
                    foreach (string line in others) SbNoteWrite(line);
                else SbNoteWrite("/" + name);
            }
            catch (Exception) { }   // older asi
        }

        // mutant: ["a note is told again in every world", "CloudedIc.Carry(kSbNoteOp, 3, 0); }", "}"]
        // mutant: ["the note does not name the save", "told += (told.Length == 0 ? \"\" : \", \") + one;", "told = \"a game\";"]
        static void SbNoteShow()
        {
            int n = CloudedIc.Carry(kSbNoteOp, 1, 0);
            if (n <= 0) return;   // none, unreadable, or an older native
            System.Text.StringBuilder all = new System.Text.StringBuilder();
            for (int i = 0; i < n; i++) all.Append((char)CloudedIc.Carry(kSbNoteOp, 2, (uint)i));
            string read = all.ToString(), told = "";
            List<string> replaced = new List<string>();
            foreach (string line in SbNoteLive(read))
            {
                if (line.StartsWith("*")) { replaced.Add(line.Substring(1)); continue; }
                string name = line.EndsWith(".sims3") ? line.Substring(0, line.Length - 6) : line;
                string one = name.Length == 0 ? "a new game" : "\"" + name + "\"";
                if (told.Contains(one)) continue;
                told += (told.Length == 0 ? "" : ", ") + one;
            }
            // mutant: ["a replace notice not shown drops the note", "shown &= SbNoteSay(", "SbNoteSay("]
            // mutant: ["a shown line of a kept note is repeated", "if (sSbNoteShown.Contains(text)) return true;", ""]
            // mutant: ["a kept note waits for the next world", "else sSbNoteSeen = false;", ""]
            bool shown = told.Length == 0 || SbNoteSay(kSbNoted + told + ". What you did since the save before is not in it.");
            foreach (string old in replaced) shown &= SbNoteSay(CloudedSaveGuardCore.ReplaceFailedNotice(old));
            if (shown) { sSbNoteShown.Clear(); CloudedIc.Carry(kSbNoteOp, 3, 0); }
            else sSbNoteSeen = false;   // kept: asked again in this world, or in the next
        }

        // from CbStep. A field, not a waiting task: a trip destroys tasks. After a trip it is written in the destination world:
        // EA's own save there writes SaveName with the travel data, and the trip's save writes only the working copy
        static void SbOweStep()
        {
            // mutant: ["a notice not shown is asked on every step", "< kSgRetryMs))", "< 0))"]
            // mutant: ["a notice not shown is dropped", "if (!sSgUnshown.Contains(text)) sSgUnshown.Add(text);", ""]
            if (!GameStates.IsTravelling && !(sSgFailed && unchecked(System.Environment.TickCount - sSgFailedAt) < kSgRetryMs))
            {
                sSgFailed = false;
                while (sSgUnshown.Count > 0 && SgShow(sSgUnshown[0])) sSgUnshown.RemoveAt(0);
                if (sSgUnshown.Count > 0) SgFailed();
                else
                {
                    if (sSbLost) { sSbLost = false; SgNotice(kSbLaterLost); }
                    // mutant: ["the next world never looks for a note", "SbNoteShow();   /* once per world */", ""]
                    if (!sSbNoteSeen) { sSbNoteSeen = true; SbNoteShow();   /* once per world */ }
                }
            }
            if (sSbList.Count == 0 || SbBusy() || GameStates.IsTravelling || SbSaveOff()) return;
            // mutant: ["the owed save is asked while EA would refuse it", "if (SgSaveRefused((Sims3.Gameplay.UI.OptionsModel)(object)Sims3.UI.Responder.Instance.OptionsModel)) return;", ""]
            if (SgSaveRefused((Sims3.Gameplay.UI.OptionsModel)(object)Sims3.UI.Responder.Instance.OptionsModel)) return;
            foreach (SbReq r in sSbList) r.Owed = false;
            if (SbPending()) return;
            // its task is gone: the player is not asked for a name out of nowhere
            // mutant: ["a Save As left by a trip opens its dialog later", "if (sSbList.RemoveAll(r => r.Name == null) > 0) SgNotice(kSbLaterLost);", ""]
            if (sSbList.RemoveAll(r => r.Name == null) > 0) SgNotice(kSbLaterLost);
            if (sSbList.Count > 0) SbStart();
        }


        // audit F2: a killed save or trip task never thaws, and then no lot pages in. Thaw once nothing has owned the freeze for kStaleMs.
        // SaveGameInProgress stays true after a killed save: our gate, entered and gone stale, shows that one is dead
        static bool sSbIdle;
        static int sSbIdleAt, sSbSwept;
        static bool sSbUpload;   // a Passport upload ran at the last sweep
        static bool sSbDead;   // a waiting save was destroyed: EA's SaveGameInProgress may stay true with no save behind it
        static void SbSweep(int now)
        {
            if (!sSaveBarrier || sSbTravel || SaveGate.Busy(now) || (!SaveGate.Held() && !sSbDead && SaveInProgress()) || sThBusy || TravelUtil.PlayerMadeTravelRequest
                || GameStates.WorldMoveRequested || GameStates.IsTravelling || GameStates.IsEditTownState) { sSbIdle = false; return; }
            // a Passport replace saves after its upload, and EA has deleted the file: a slow upload is not a dead owner. The count starts again when it ends.
            bool up = SgUploading();
            if (!sSbIdle || up != sSbUpload) { sSbIdle = true; sSbUpload = up; sSbIdleAt = now; return; }
            if (unchecked(now - sSbIdleAt) <= (up ? SaveGate.kUploadMs : SaveGate.kStaleMs)) return;
            // Reset first: nobody stamped the gate all this time (a live save under it would), so a save left under it is dead too
            sSbIdle = false; sSbDead = false; SaveGate.Reset(); SaveThaw(); sSbSwept++;
            sSgReplacedTask = 0; SgReplacedDone(false);   // replaced and never written: say where the old save is
            CloudedCore.TripWait = false;   // the trip that froze is gone and the world plays on
            if (sSgPassport || sSgPrePaged.Count > 0) SgPreEnd(false);   // a replace whose save never came: its lots may go out again
            string l = "save-barrier: thawed, its owner is gone why=" + sSbWhy + " n=" + sSbSwept;
            ShortcutLog(l); DiagLine(l);
        }

        // native ClSavePre's nets (ClSlFlush / ClOutAbortImpl) count their fires; the barrier reads the count around the write
        static int SbNet() { try { return CloudedIc.Version() >= 3 ? (int)CloudedIc.PageInCost(100) : 0; } catch (Exception) { return 0; } }

        static int sSbWrote;   // saves EA wrote: a save gone over does not roll back a newer good one's keep data
        delegate bool SbOwnFn();

        static ulong sSbRelisted;   // the task whose unwritten save is already listed again (or owed): nobody lists or writes it twice

        // a save that cannot wait for the running one (no task to yield in) is listed and written after it (rule 12-27)
        // newName: it lost its own file, so the worker picks a free one right before its write and tells it
        // mutant: ["a save that cannot wait is only told", "&& SbQueueLater(name, saveAs, newName))", "&& false)"]
        static void SbBusyTell(string kind, string name, bool saveAs, bool newName)
        {
            if (!CloudedSaveGuardCore.Told(kind)) return;
            if ((name != null || saveAs) && SbQueueLater(name, saveAs, newName))
            {
                sSbRelisted = Simulator.CurrentTask.Value;
                SgNotice("Not saved yet. " + (newName ? "It is saved under a new name" : name == null ? "You are asked for a name" : "It is saved as " + CloudedSaveGuardCore.Bare(name)) + " as soon as that is possible.");
            }
            else SgNotice(CloudedSaveGuardCore.ForKind(kind, CloudedSaveGuardCore.kBusyNotice));
        }

        // a save not written with no SaveHook to follow: listed once, written under a new name as soon as saving is allowed. Its notice
        // is the only one: a late task's retry sees it listed. No yield here. false = it cannot be listed
        // mutant: ["the worker's own write is listed again", "if (me != 0 && me == sSbTask.Value) return true;", ""]
        // mutant: ["a listed save is told twice", "if (me != 0 && me == sSbRelisted) return true;", ""]
        static bool SbListLost(string tell = "Not saved yet. It is saved under a new name as soon as that is possible.")
        {
            ulong me = Simulator.CurrentTask.Value;
            if (me != 0 && me == sSbTask.Value) return true;   // the worker's own write: SbWork tries again and tells
            if (me != 0 && me == sSbRelisted) return true;
            string name = SbAsked();
            // queue off: the caller tells; marked so the late retry of this task adds no second notice
            // mutant: ["with the queue off a late save is told twice", "sSbRelisted = me; return false;", "return false;"]
            if (!Instantiator.kCloudedSaveQueue) { sSbRelisted = me; return false; }
            if (name == null) return false;
            // the player's own request for this file saves the game: never replaced
            SbReq listed = sSbList.Find(x => x != sSbNow && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
            // listed to be written under this very name: no new name is promised
            // mutant: ["a listed request is told as a new name", "if (!listed.NewName) tell", "if (false) tell"]
            if (listed != null) { if (!listed.NewName) tell = tell.Replace("It is saved under a new name as soon", "It is saved as soon"); }
            else
            {
                SbAdd(name, false, true);   // owed: SbOweStep starts the worker, after a trip too
                sSbList[sSbList.Count - 1].NewName = true;
            }
            sSbRelisted = me;
            SgNotice(tell);
            return true;
        }

        // a hung save whose claim was dropped writes no file any more: the worker writes the game under a new name.
        // Not when this task listed it already. With saving off by now (a trip came during the hung write) it waits in the list
        // mutant: ["a late save that fails into a trip is silent", "|| sSbRelisted == Simulator.CurrentTask.Value) return;\n            SbBusyTell", "|| sSbRelisted == Simulator.CurrentTask.Value || SbSaveOff()) return;\n            SbBusyTell"]
        static void SbLateRetry(bool travel, string kind, string asked)
        {
            if (!SbLate() || CloudedSaveGuardCore.Ignored(travel, kind) || sSbRelisted == Simulator.CurrentTask.Value) return;
            SbBusyTell(kind, asked, false, true);   // late
        }

        // waits up to 30 s for the running save to end; throws when this save's task is destroyed
        // rule 12-27: a second save queues behind the running one, ceiling SbTurn; never two writes, never a refusal
        // asked = the request's file, read before any wait: a newer save renames SaveName. null = a Save As with no name yet, or not known:
        // destroyed by a trip, it must not owe the current one
        // mutant: ["a queued save gives up after the travel ceiling", "SbWait(kind, System.Environment.TickCount, true, asked);", "SbWait(kind, System.Environment.TickCount, false, asked);"]
        static void SbQueue(string kind, string asked) { SbWait(kind, System.Environment.TickCount, true, asked); }
        const int kSbLentMs = 600000;   // hard ceiling on a live owner: the player is never stopped
        // an owner that hangs in EA's write would leave a move or travel on its loading screen for good
        static bool SbHung(string kind, int waited)
        {
            if (!SbLent() || waited < kSbLentMs || SbLate()) return false;   // a late task drops nobody: it waits the newer save out
            SbDrop();
            string c = "save-barrier: the running save hung for 10 minutes, its name claim is dropped and this save goes on kind=" + kind;
            ShortcutLog(c); DiagLine(c);
            SgNotice("The save before this one stopped responding. This one goes on now."); return true;
        }
        // one turn of a wait for the running save. true = it hung, its claim is dropped. The ceiling counts turns with no progress:
        // a save that stamps the gate is alive, and a claim under it starts from 0 again
        // mutant: ["a queued save waits on a hung owner for ever", "return SbHung(kind, waited);", "return false;"]
        // mutant: ["a slow save that shows progress is cut off", "if (SbBusy()) waited = 0;", ""]
        static bool SbTurn(string kind, ref int last, ref int waited, ref ulong by)
        {
            int now = System.Environment.TickCount; waited += Math.Min(unchecked(now - last), 1000); last = now;
            if (sSbBy.Value != by) { by = sSbBy.Value; waited = 0; }   // the ceiling is each owner's own
            if (SbBusy()) waited = 0;
            return SbHung(kind, waited);
        }
        static void SbWait(string kind, int t0, bool queued, string asked)
        {
            int last = t0, waited = 0;   // awake time only: TickCount counts a sleeping laptop, so a turn adds 1 s at most
            ulong by = sSbBy.Value;
            while (queued ? SbBusy() || SbLent() : SaveGate.Wait(System.Environment.TickCount, t0) || SbLent()) {
                if (SbTurn(kind, ref last, ref waited, ref by)) break;
                try { SaveSleep(0); }
                catch (Sims3.SimIFace.ResetException)
                {   // audit J3b-1: this task was destroyed, do not write
                    sSbDead = true;
                    string d = "save-barrier: a waiting save was destroyed, nothing written kind=" + kind;
                    SbDestroyed(kind, asked);
                    ShortcutLog(d); DiagLine(d); throw;
                }
                catch (Exception) { break; }   // not in a task: the other save cannot go on
            }
            string l = "save-barrier: " + kind + " waited for another save ms=" + unchecked(System.Environment.TickCount - t0) + " still-running=" + (SbBusy() ? 1 : 0);
            ShortcutLog(l); DiagLine(l);
        }

        // the options menu's save, before its pre-work: a refused save must do none, else its tail would undo the running save's (BuSaveDetach)
        // No gone-target exception: EA's OptionsModel deletes the file only after its name dialog, inside SaveOrig, so nothing is deleted yet.
        static bool SbOptionsRefused(bool useSaveName, bool forceSaveAs)
        {
            string kind = SgSaveKind();
            if (!SbBusy() && !SbLent()) return false;
            string asked = forceSaveAs ? null : SbTarget(useSaveName);
            // never refused, but not into an owned SaveName either
            if (CloudedSaveGuardCore.Ignored(false, kind)) { SbWait(kind, System.Environment.TickCount, false, asked); return false; }
            SbQueue(kind, asked);
            if (!SbBusy()) return false;   // still busy = not in a task, the other save cannot go on from here
            ShortcutLog("save-barrier: refused before its pre-work, another save is still running");
            SbBusyTell(kind, asked, forceSaveAs, false);
            return true;
        }

        static uint SbRun(bool travel, string kind, SaveBarrierCore.Write write)
        {
            int t0 = System.Environment.TickCount;
            if (sSbRelisted == Simulator.CurrentTask.Value) sSbRelisted = 0;   // an older save of this task
            bool off0 = SbSaveOff();   // our own saves under a held trip start this way and are not stopped
            string name = sCnAsked; sCnAsked = null;   // CnSave, the line before: this request's own, kept across every wait below
            string last = sCnName;
            // an unnamed save asks about the last named file now: the previous save's answer is from before it was written
            bool gone = name == null ? last != null && !CnThere(last) : !CnThere(name);
            SaveRun run = SaveRun.Cur = new SaveRun();   // this save's own, until it returns; a yield of any other hands it back
            run.NoPageIn = SgNoPageInTake(kind, name);   // test only
            string asked = name != null ? CloudedSaveGuardCore.File(name) : SbAsked();   // ours: no yield yet, a newer save renames SaveName later
            run.SepJoin(Simulator.CurrentTask.Value);
            // mutant: ["a kept name is written over", "if (SepKept.Refuses(name, CnThere) || run.sSgKeepOld)", "if (run.sSgKeepOld)"]
            // mutant: ["a town move goes on after a kept name refused its save", "if (kind == CloudedSaveGuardCore.kMove) run.MoveBegin(Simulator.CurrentTask.Value);", ""]
            if (SepKept.Refuses(name, CnThere) || run.sSgKeepOld)   // before every rule that writes anyway (docs/1061)
            {
                if (SgNewNameFollows(kind))
                {
                    if (kind == CloudedSaveGuardCore.kMove) run.MoveBegin(Simulator.CurrentTask.Value);   // else MoveHook finds no refusal and the unsaved town is lost
                    run.sSgKeepOld = true;   // SaveHook writes under a new name
                    return 11;   // kPreSaveCallbackFailure: nothing written, the save of this name stays
                }
                run.sSgKept = kind != CloudedSaveGuardCore.kHold;   // the hold writes nothing
            }
            CnApply(name ?? last, gone);   // the town move's dry run reads it
            bool move = kind == CloudedSaveGuardCore.kMove && ThOn();
            if (move) run.MoveBegin(Simulator.CurrentTask.Value);   // stays refused when the save is refused or throws
            // mutant: ["a hold that fails stops a move", "if (move) ThTry(kind);", "if (move && !ThTry(kind) && !gone) return 11;"]
            if (move) ThTry(kind);   // never stops the move (ThHold returns true on every path)
            // never refused: EA ignores the result (travel, town move), or the target file is gone and a refusal leaves none
            bool mustWrite = CloudedSaveGuardCore.Ignored(travel, kind) || gone;
            if (SbBusy() || SbLent())
            {
                if (mustWrite) SbWait(kind, t0, false, asked); else SbQueue(kind, asked);
            }
            if (SbBusy() && !mustWrite)
            {   // 11 = eLoadSaveErrorCode.kPreSaveCallbackFailure, as the guard's refusal: EA keeps the old file
                string l = "save-barrier: refused, another save is still running kind=" + kind;
                ShortcutLog(l); DiagLine(l);
                SbBusyTell(kind, asked, false, false);
                return 11;
            }
            bool keepTravel = SbBusy() && sSbTravel;   // going ahead over a travel save: its freeze is not ours to drop
            // set only by a save that goes ahead: a refused second save must not change the running town-move save's
            CloudedSaveGuardCore.MoveCancels = move;
            if (name != null) { gone = !CnThere(name); if (CnOn() || HhbOn() || ShortcutOn("repairlostsim")) sCnAttempt++; }   // asked again after the wait
            int token = SaveGate.Enter(System.Environment.TickCount, name ?? last, gone); CnApply(SaveGate.Name, SaveGate.Gone); sSbDead = false;
            // another save may come in over this one while it waits for frames: a save that can be refused is not written over it (SbOver)
            bool over = false;
            SbOwnFn own = delegate
            {
                if (SaveGate.Last == token) return true;
                over = !mustWrite;
                return mustWrite;
            };
            // EA checked IsSaveDisabled before our waits: asked again at the write itself, the redo and SbOver included
            // mutant: ["a save is written into a trip that came during its wait", "if (!SbSaveOff()) return ea();", "return ea();"]
            if (!mustWrite && !off0 && kind != CloudedSaveGuardCore.kMove)
            {
                SaveBarrierCore.Write ea = write;
                write = delegate { if (!SbSaveOff()) return ea(); SbOwe(kind, asked); return 11; };
            }
            bool done = false;
            try
            {
                uint r = SbRunRedo(travel, kind, write, own); if (move) run.MoveCancel = r != 0;
                done = true;
                if (over && r == 11) r = SbOver(travel, kind, write, own, ref over, ref token, name ?? last, asked);
                // mutant: ["a late save is not tried again", "SbBusyTell(kind, asked, false, true);   // late", ";"]
                if (r != 0 && !over) SbLateRetry(travel, kind, asked);
                // the move's first write failed: the separate save's one redo runs (a new name). Not after MoveRedo: that was the one
                // mutant: ["a failed move write gets no second try", "if (move && r != 0 && !run.sSgKeepOld && sSgMoveRedo != Simulator.CurrentTask.Value)", "if (false)"]
                // mutant: ["a move is tried a third time", "&& !run.sSgKeepOld && sSgMoveRedo != Simulator.CurrentTask.Value)", "&& !run.sSgKeepOld)"]
                if (move && r != 0 && !run.sSgKeepOld && sSgMoveRedo != Simulator.CurrentTask.Value) run.sSgKeepOld = run.sSgMoveFailed = true;
                if (r == 0 && !travel) SaveGate.Saved(token, name ?? last);
                if (travel && sSaveBarrier) sSbTravel = true;   // a save under this one that failed meanwhile cleared it
                return r;
            }
            finally
            {
                SaveGate.Leave(token);
                // mutant: ["a late save that throws is not tried again", "if (!done) SbLateRetry(travel, kind, asked);", ""]
                if (!done) SbLateRetry(travel, kind, asked);
                // audit F2: a travel save that threw or was destroyed writes nothing more, and nothing else ever thaws its freeze
                if (travel && !done) { if (!keepTravel) sSbTravel = false; if (!SbBusy()) SaveThaw(); }
            }
        }

        // docs/1001 §5: a save that failed with carried lots before EA's backup and copy steps is written again at once with every
        // lot paged in; the player sees EA's error only if that fails too
        // rule 12-27: the newer save is done first. It wrote this file: this one is done too. Else this one is written, once more.
        // mutant: ["a covered save is written again", "if (SaveGate.Covered(token, name)) return 0;", ""]
        // mutant: ["a save gone over is given up", "over = false; SaveGate.Leave", "return 11; SaveGate.Leave"]
        static uint SbOver(bool travel, string kind, SaveBarrierCore.Write write, SbOwnFn own, ref bool over, ref int token, string name, string asked)
        {
            int t0 = System.Environment.TickCount;
            uint r = 11;
            const int kSbOverMs = 600000;
            // gone over again while it waited: queued again, up to the wall clock ceiling; once more after it (the Busy break below: only when the other save stopped)
            int extra = 1;
            // mutant: ["gone over twice is given up", "while (over && r == 11 && (unchecked", "while (false && (unchecked"]
            do
            {
                SaveGate.Leave(token);   // else the wait below is for ourselves
                SbQueue(kind, asked);
                if (SaveGate.Covered(token, name)) return 0;
                if (SbBusy()) break;   // not in a task: the other save cannot go on
                over = false; SaveGate.Leave(token);
                token = SaveGate.Enter(System.Environment.TickCount, name, name != null && !CnThere(name)); CnApply(SaveGate.Name, SaveGate.Gone); sSbDead = false;
                r = SbRunRedo(travel, kind, write, own);
            }
            while (over && r == 11 && (unchecked(System.Environment.TickCount - t0) < kSbOverMs || extra-- > 0));
            if (r != 11 || !over) return r;
            string l = "save-barrier: refused, another save went over this one kind=" + kind;
            ShortcutLog(l); DiagLine(l);
            // mutant: ["a save refused for good gets no second try", "SbBusyTell(kind, asked, false, true);   // gone over", ";"]
            if (CloudedSaveGuardCore.Told(kind)) SbBusyTell(kind, asked, false, true);   // gone over
            else SgNotice(CloudedSaveGuardCore.ForKind(kind, CloudedSaveGuardCore.kBusyNotice));
            return r;
        }

        // true = refuse this write, so that the redo writes under a new name. false = no old file can be lost by going on
        // mutant: ["a second try is refused again", "|| SaveRun.Cur.sSgNewName || (sSgMoveRedo != 0 && sSgMoveRedo == Simulator.CurrentTask.Value)", ""]
        static bool SbMoveLost(string names, bool there)
        {
            SaveRun.Cur.sSgMoveFailed = true;
            SgSay(CloudedSaveGuardCore.MoveSimNotice(names));
            if (!there || SaveRun.Cur.sSgNewName || (sSgMoveRedo != 0 && sSgMoveRedo == Simulator.CurrentTask.Value)) return false;
            SaveRun.Cur.sSgKeepOld = true;
            return true;
        }

        static uint SbRunRedo(bool travel, string kind, SaveBarrierCore.Write write, SbOwnFn own)
        {
            try { return SbRunTwice(travel, kind, write, own); }
            finally { SgManifestTell(); }   // after the second write: told once, and only what is true at the end
        }

        // docs/1001 §10: redone only when native says OUR carry write broke (CarryBroke, read before CarryReset); EA's own failure,
        // its copy over the old save among them, returns the same codes and is not redone: EA's error, the old save and .backup stay
        static uint SbRunTwice(bool travel, string kind, SaveBarrierCore.Write write, SbOwnFn own)
        {
            int carried, broke;
            uint r = SbRunOnce(travel, kind, write, own, out carried, out broke);
            if (CloudedCarryCore.RedoRefused(travel, carried, r, broke)) { CarryRedoRefuse(r, carried, broke); return r; }
            if (!CloudedCarryCore.Redo(travel, carried, r, broke)) return r;
            // native must also have seen neither the backup nor the copy step (no answer = false): past them the old save is no longer whole
            bool untouched = false;
            try { untouched = CloudedIc.Version() >= 3 && CloudedIc.PageInCost(101) == 1; } catch (Exception) { }
            if (!untouched) return r;
            string l = "clouded carry: save failed r=" + r + " carried=" + carried + " native=" + CloudedCarryCore.BrokeName(broke) + ", writing it again with every lot paged in";
            ShortcutLog(l); DiagLine(l);
            sCarryRedo = true;
            try
            {
                uint first = r;
                r = SbRunOnce(travel, kind, delegate { return CloudedCarryCore.RedoWrite(CslDeferCount()) ? write() : first; }, own, out carried, out broke);
            }
            finally { sCarryRedo = false; }
            l = "clouded carry: save written again r=" + r;
            ShortcutLog(l); DiagLine(l);
            return r;
        }

        // marked urns go only in the travel save's own write, past every check of ours that can refuse it (never on the copy-only
        // path, which is a refusal). A frame for the destroy, then the parked urns again: a detach may have run in it
        static void BuDestroyAtWrite()
        {
            if (!BuDestroyDoomed() || !Simulator.CheckYieldingContext(false)) return;
            SaveSleep(0);
            try { BuSaveAttach(); } catch (Exception x) { ShortcutLog("bornurn: save attach threw " + x.GetType().Name); }
        }

        static uint SbRunOnce(bool travel, string kind, SaveBarrierCore.Write write, out int carried)
        {
            int broke;
            return SbRunOnce(travel, kind, write, null, out carried, out broke);   // the town move's dry run: writes nothing
        }

        // broke: native's answer whether OUR carry write broke in this save (Carry op 18: 1 / 0; -1 unknown or nothing carried)
        static uint SbRunOnce(bool travel, string kind, SaveBarrierCore.Write write, SbOwnFn own, out int carried, out int broke)
        {
            carried = 0; broke = -1;
            SgDisarm();   // a save that threw before EA's left its arm; this run arms its own later
            long t0 = CbNowUs();
            double ms = 0;
            // first: every NPC we made Sim-less has a Sim in the file (DesimSave.cs); refused = EA's generic save error, nothing written
            CbListRetry();   // an owed lot list is tried again before this save; still owed, the save goes through
            try { CloudedIc.Carry(13, 1, 0); } catch (Exception) { }   // no keep arm left over from a save that never reached EA's write
            SaveFreeze(kind);
            bool ownMove = !travel && CloudedSaveGuardCore.Written(travel, kind), over = false;
            sSgMove = ownMove;
            bool trip = travel || ownMove || kind == CloudedSaveGuardCore.kHold || sThEdit;
            sSgTrip = trip;
            int wrote = sSbWrote;
            string noSim = null;
            // a direct LoadSaveManager.SaveGame skips OptionsModel's flush; before DsBeforeSave, which makes the taken Sims again. Empty lists: nothing
            // mutant: ["no scene flush in the barrier", "try { ScnSaveFlush(); } catch (Exception) { }", ""]
            // mutant: ["no bus flush in the barrier", "try { FsbSaveFlush(); } catch (Exception) { }", ""]
            if (travel || sSgMove) try { ScnTravelShow(); } catch (Exception) { }
            try { ScnSaveFlush(); } catch (Exception) { }
            try { FsbSaveFlush(); } catch (Exception) { }
            // parked Sims woken: SaveTravelHook and a direct SaveGame skip SaveHook's flush, and a parked task would be saved inside our sleep
            // mutant: ["no parked flush in the barrier", "try { FpSaveFlush(); } catch (Exception) { }", ""]
            try { FpSaveFlush(); } catch (Exception) { }
            try { sDsInSave = true; noSim = DsBeforeSave(travel, kind); }
            catch (Sims3.SimIFace.ResetException) { try { DsThrowCleanup(); if (!SaveGate.Shared()) DvClear(); } finally { SaveThaw(); } throw; }   // destroyed task: nothing is written
            catch (Exception x) { noSim = DsCheckThrew("DsBeforeSave", x, false) ? "?" : null; sCnCopy = sCnGo = false; sCnWarn = null; try { LsRecordThrown(); } catch (Exception) { } DsThrowCleanup(); }
            finally { sDsInSave = false; }
            bool there = !CloudedSaveGuardCore.TargetGone, copy = there && kind != CloudedSaveGuardCore.kMove && noSim != null && sCnCopy, go = there && noSim != null && sCnGo, asked = false;   // kClearLostNpc: refused as well, but the old save is copied first
            int saves = SaveRun.Saves;
            // a town move's write is never refused for good: the old save stays and the redo writes under a new name
            // mutant: ["a move with a lost Sim writes over the old save", "noSim != null && !go && SbMoveLost(noSim, there)", "false"]
            bool moveLost = kind == CloudedSaveGuardCore.kMove && noSim != null && !go && SbMoveLost(noSim, there);
            // a town move never overwrites the old save without a Sim: refused here, MoveHook writes it under a new name
            if (moveLost) { if (saves == SaveRun.Saves && !SaveGate.Shared()) DvClear(); SaveThaw(); return (uint)Sims3.SimIFace.LoadSaveManager.eLoadSaveErrorCode.kOtherError; }
            bool ignored = travel || sSgMove || kind == CloudedSaveGuardCore.kHold || kind == CloudedSaveGuardCore.kMove;   // EA goes on whatever the answer
            bool kept = SaveRun.Cur.sSgKept;   // a kept name written over: no new name can follow (a direct SaveGame)
            string warn = null;   // written without these Sims
            if (noSim != null)
            {
                if (!copy && !go && ignored) { if (kind != CloudedSaveGuardCore.kHold) DsRefuse(noSim); }   // its notices only; the hold writes nothing
                else if (!SbNameFree(kind)) { warn = noSim; copy = go = false; }
                else if (!copy && !go) { SbNewName(kind, noSim); if (saves == SaveRun.Saves && !SaveGate.Shared()) DvClear(); SaveThaw(); return 11; }   // the direct-save list is the running saves' together
            }
            int copied = -1;
            bool blocked = false;   // no copy and no setting aside: not written over
            List<ulong> paged = new List<ulong>();
            // rollback data: an EA write that failed keeps the last good save's re-cloud keep data
            Dictionary<ulong, List<string>> rcSaved = new Dictionary<ulong, List<string>>(sRcSaved), rcPose = new Dictionary<ulong, List<string>>(sRcSavedPose);
            ulong rcGuid = sRcSavedGuid; long rcTicks = sRcSavedTicks;
            sSgSaved = rcSaved;   // RcSaveBegin clears the live one before the guard needs it
            bool settled = true;
            int passes = 0, net0 = 0, sims0 = SbSims(), sims1 = -1;
            bool notSettled = false;
            // merge 1212: the lane's refusal (docs/370 §10.2): a normal save with a deferred lot still out is not written (11 =
            // eLoadSaveErrorCode.kPreSaveCallbackFailure, EA keeps the old file); the barrier's rollback restores the keep data
            // our queued interactions out around EA's own write only (SaveOwn.cs): everything above may wait frames, and in one of
            // them a Sim could start the stand-in
            // mutant: ["our interactions written", "SoOut();", ""]
            SaveBarrierCore.Write inner = write, raw = delegate { SoOut(); try { return inner(); } finally { SoBack(); } };
            SaveBarrierCore.Write ea = delegate { return DsWriteLinked(raw); };
            // warned before: written, behind a safety copy of the old save (armed right at EA's call, so no refusal leaves it armed)
            SaveBarrierCore.Write linked = ea;
            if (go) ea = delegate { int res = 0; try { return sCn.GoRun(sCnLostNow, sCnName, CnCarry(), delegate { return linked(); }, out res); } finally { sCnGoRes = res; } };
            // hh-allow: docs/1024 "Save write gate": writes the whole save, exempts no Sim
            write = delegate { if (CbLive()) RsSaveCheck(); if (CbLive()) SgWriteJudge(travel, kind, notSettled); if ((warn != null || kept) && kind != CloudedSaveGuardCore.kHold) { copied = SbCopyOld(travel); if (blocked = copied == -1 && !travel && CbLive() && sSgName.Length > 0 && !CloudedSaveGuardCore.TargetGone) { SgNotWritten(); return 11; } } return SgKeepWrite(travel, kind, delegate { return SgManifestWrite(travel, kind, delegate { return FcL1SaveWrite(ea); }); }); };
            // hh-allow: test only (saveguard-nopagein): skips the out-lot checks; SgSampleRefuses keeps household and unknown-scope lots
            string sample = SaveRun.Cur.NoPageIn;
            if (sample != null) write = delegate
            {
                if (CbLive()) RsSaveCheck();
                // lots that are in keep the short-lot and urn refusals and the full copy
                return SgSampleWrite(travel, kind, sample, delegate { return FcL1SaveWrite(ea); });
            };
            // never SgKeepWrite: it would write the save without the Sim
            if (copy) write = delegate { asked = true; if (!CbLive()) return 11; RsSaveCheck(); SgWriteJudge(travel, kind, notSettled); return CnCopy(ea); };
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
                        catch (Sims3.SimIFace.ResetException) { throw; }   // destroyed: rollback, thaw, no write
                        catch (Exception x) { ShortcutLog("save-barrier: settle threw " + x.GetType().Name + ": " + x.Message); return !sSgOff; }   // run again (capped); the write's refusal decides
                    },
                    delegate { notSettled = true; SbNotSettled(sSbPassN); },
                    delegate
                    {
                        DsWatchTick(false); ms = (CbNowUs() - t0) / 1000.0; sims1 = SbSims(); SmmCost(0, null); net0 = SbNet();
                        if (own != null && !over) over = !own();   // gone over while it settled: no rows of its own over the newer save's
                        if (!over) SbSnapshot(travel, kind, paged);
                    },
                    delegate
                    {   // asked twice: DvRecheck may wait for frames
                        if (over || own != null && (over = !own())) return 11;
                        sSgMove = ownMove; sSgTrip = trip;
                        bool moveOnly = kind == CloudedSaveGuardCore.kMove && !go;
                        string unmade = DvRecheck(travel || ownMove || kind == CloudedSaveGuardCore.kHold, moveOnly, there, kind);
                        if (unmade != null) { if (moveOnly) return (uint)Sims3.SimIFace.LoadSaveManager.eLoadSaveErrorCode.kOtherError; if (SbNewName(kind, unmade)) return 11; warn = unmade; }
                        if (own != null && (over = !own())) return 11;
                        sSgMove = ownMove; sSgTrip = trip;
                        SgDisarm();   // a save beside this one that threw between its arm and EA's write left that arm; write() arms its own
                        // mutant: ["a late save is not told it was not made", "SbTellLate(kSbNotMade); ", ""]
                        if (SbLate()) { if (CloudedSaveGuardCore.Ignored(travel, kind) || kind == CloudedSaveGuardCore.kHold) { SbTellLate(kSbNotMade); } return 11; }   // hung past SbWait's ceiling: the name is no longer this save's
                        return write();
                    },
                    delegate
                    {
                        if (sSbWrote != wrote) return;   // a save over this one was written since: its keep data stays
                        CbSnapClear();   // the reload takes the row path
                        sRcSaved.Clear(); sRcSavedPose.Clear();
                        foreach (KeyValuePair<ulong, List<string>> e in rcSaved) sRcSaved[e.Key] = e.Value;
                        foreach (KeyValuePair<ulong, List<string>> e in rcPose) sRcSavedPose[e.Key] = e.Value;
                        sRcSavedGuid = rcGuid; sRcSavedTicks = rcTicks;
                    },
                    SaveThaw, out passes, out settled);
            }
            finally
            {
                try { if (!SaveGate.Shared()) DvClear(); } catch (Exception x) { ShortcutLog("directsave: clear threw " + x.GetType().Name); }   // DvTick tries again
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
                broke = carried > 0 ? CarryBroke() : -1;
                if (!SaveGate.Shared()) CarryReset();   // docs/1001: the marks are the running saves' together; the last one drops them
            }
            if (r == 0) { sCn.Written(); sSbWrote++; SgUnsureWritten(); }
            if (over) { carried = 0; go = copy = false; }   // refused as gone over: not written again, and go / copy are the other save's
            if (blocked) carried = 0;   // told in the write, or SaveHook writes a new name
            if (r == 0 && warn != null && kind != CloudedSaveGuardCore.kHold) { SgNotice(SbWho(warn) + " could not be put back in the world. The game was saved anyway, but " + SbWho(warn) + " may be missing from this save." + SbCopyText(copied)); DsTold(); SaveRun.Cur.sSgWarned = true; }
            // not written: SaveHook tells the Sim with its own failure notice
            if (r != 0 && warn != null) SaveRun.Cur.sSgSimOut = SbWho(warn);
            if (r == 0 && kept) SgNotice("The game was saved under this name." + SbCopyText(copied));
            if (go)
            {
                string gl = "desimsave: save goes on without a Sim for " + noSim + " copy=" + sCnGoRes + " r=" + r; ShortcutLog(gl); DiagLine(gl);
                if (r == 0) SgNotice(ClearNpcCore.GoText(noSim, sCnGoRes == 1));
                else if (sCnGoRes == -1) { carried = 0; SbNewName(kind, noSim); }   // no copy: nothing written over the old save, SaveHook takes a new name
            }
            if (copy)
            {
                carried = 0;   // the refusal is meant: SbRunRedo must not write it again
                if (r == 0) SgNotice(ClearNpcCore.WroteText(noSim));   // the native missed its copy-only order: Sims are lost, never silently
                if (r != 0 && asked) SbNewName(kind, noSim);   // copy made or failed: not written over, SaveHook takes a new name; not asked: DvRecheck did it
            }
            return r;
        }

        // Rule 12-27: a save is never refused for a lot. The checks only fill the copy lists; a throw inside them is ignored here too.
        // The travel hold writes nothing, so it keeps its answer (BuSaveRefuse, ThHold).
        // mutant: ["a lot refuses the save again", "SaveRun.Cur.sSgWrite = true;", ""]
        static void SgWriteJudge(bool travel, string kind, bool notSettled)
        {
            SaveRun.Cur.sSgWrite = true;
            try { CslSaveRefuse(travel, kind, notSettled); SgRefuse(travel, kind); BuSaveRefuse(travel, kind); }
            finally { SaveRun.Cur.sSgWrite = false; }
        }

        // rule 12-27: a Sim or a kept name never stops a save. A new name while one can still follow (the old save stays untouched); else
        // written over the old one behind a full copy, and the player is told.
        static bool SbNameFree(string kind) { return !SaveRun.Cur.sSgNewName && SgNewNameFollows(kind); }

        static bool SbNewName(string kind, string names)
        {
            if (!SbNameFree(kind)) return false;
            SaveRun.Cur.sSgKeepOld = true;   // SaveHook writes under a new name
            SaveRun.Cur.sSgSimOut = SbWho(names);   // told there, once, with that name
            string l = "save: kept as it was, new name, no Sim for " + names; ShortcutLog(l); DiagLine(l);
            DsTold();
            return true;
        }

        static string SbWho(string names) { return string.IsNullOrEmpty(names) || names.Contains("?") ? "A neighborhood Sim" : names; }

        // 1 = a copy stands, 2 = no older save, else none could be made
        static int SbCopyOld(bool travel)
        {
            if (SaveRun.Cur.sSgCopied || SaveRun.Cur.sSgCopyHeld && !SaveRun.Cur.sSgNewName) return 1;
            string file = travel ? SgTripSave() : sSgName.Length == 0 ? "" : sSgName + ".sims3";
            int c = SbKeepOld(file, 0);
            // no copy (disk full): the old save itself is set aside, which needs no space. Never on a trip: its write is not that file
            return c == -1 && !travel ? SbKeepOld(file, 1) : c;
        }

        static string SbCopyText(int c)
        {
            return c == 1 ? " A safety copy of your previous save is kept in your Saves folder." : c == 2 ? "" : " No safety copy of your previous save could be made.";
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
            bool noPageIn = SaveRun.Cur.NoPageIn != null;   // test only
            if (!noPageIn)
            {
                work += CslPageInDeferred(travel ? "travel save" : "save");
                work += RecloudSavePageInCount();
                work += ScPageInAll(paged);
            }
            // c. checks (replay, twins, data-object sweep, late kills, kept spawns), d. catch-up runs
            work += CbSaveFlush(travel, sSbPassN == 1);
            if (sCxJobs.Count > 0) { work += sCxJobs.Count; CxDrainAll(travel ? "travel" : "save"); }
            // d. every lot still out, for whatever reason its page-in was refused; never settled while one is
            if (noPageIn) return work > 0;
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
            try { RhHhSaveIds(); } catch (Exception) { }   // docs/1016 sec. 20: here, not in CbSaveFlush, because the settle passes sleep
            try { CslAlarmBackRaw(true, travel ? "travel save" : "save"); } catch (Exception) { }   // docs/418 §4.1: never written parked
            try { if (CbLive()) CbClock(); } catch (Exception) { }   // b2 1208: the manifest is named by the clock of this write
            if (!travel) { try { if (CbLive()) CbSaveSnapTake(); } catch (Exception) { } }   // §82 snapshot (travel keeps the row path)
            CslStageStep(kind);   // §212: the defer list after every page-in
            // audit F6: CbStep may have detached the parked urns while this save waited (a dialog, another save), so attach again (idempotent)
            if (kind != CloudedSaveGuardCore.kHold) try { BuSaveAttach(); } catch (Exception x) { ShortcutLog("bornurn: save attach threw " + x.GetType().Name); }
            // complete mode: changed re-clouded lots paged in by D3 re-cloud after the save too (RcOut's rules still decide)
            if (ScOn()) foreach (ulong id in sRcSaved.Keys) if (!paged.Contains(id) && CbIndex(id) < 0 && LotManager.GetLot(id) != null) paged.Add(id);
        }
    }
#endif
}
