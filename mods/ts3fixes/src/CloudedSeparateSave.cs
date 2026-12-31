using System;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // mutant: ["a throw lets EA delete", "bool keep = true;", "bool keep = false;"]
    // mutant: ["a running save lets EA delete", "if (!SbBusy())\n            {", "keep = false; if (!SbBusy())\n            {"]
    // mutant: ["a lot still out lets EA delete", "keep = copy < 0;", "keep = false;"]
    // mutant: ["the kept file has no lot names", "SepKeptNotice(name, SgLotNames(SgOutChecked()))", "SepKeptNotice(name, null)"]
    // mutant: ["a kept file leaves the freeze", "if (keep) SgPreEnd(false);", ""]
    // mutant: ["Save As over a kept file is written", "SaveRun.SepKeepOld(Simulator.CurrentTask.Value);", ""]
    // mutant: ["the new-town name is not kept", "return !SgKeepName(fileName);", "return !SgBeforeDelete(fileName);"]
    // mutant: ["the Passport name is not kept", "&& !SgKeepName(fileName) &&", "&& !SgBeforeDelete(fileName) &&"]
    // mutant: ["the kept name stays the save's name", "m.SaveName = SepKept.Restore(m.SaveName);", ""]
    // mutant: ["Save As leaves the refused name", "if (!saved && (forceSaveAs || fresh != null || run != null && run.sSgKeepOld)) m.SaveName = old;", ""]
    // mutant: ["a Passport upload that did not start leaves the freeze", "if (!SgUploading()) SgPassportEnd();", ""]
    // mutant: ["a slow Passport upload is swept like a dead save", "sSgUpload.GetValue(null) != null; }", "false; }"]
    // mutant: ["a running Passport upload loses the freeze", "if (!SgUploading()) SgPassportEnd();", "SgPassportEnd();"]
    // mutant: ["a failed Passport upload still counts as running", "sSgUploadFailed = true; ", ""]
    // mutant: ["a new Passport upload after a failed one is not seen", "sSgUploadFailed = false; ", ""]
    // mutant: ["a failed Passport upload leaves the freeze", "sSgUploadFailed = true; SgPassportEnd();", "sSgUploadFailed = true;"]
    // mutant: ["a second separate save writes over the first", "foreach (string t in tried) add(t); return CnAny(add); });", "foreach (string t in tried) add(t); return false; });"]
    // mutant: ["a kept name stays refused after the player agreed", "SepKept.Agreed(name);", ""]
    // mutant: ["an agreed replace still goes to our new name", "if (SgSameName(name, sSgOursFrom)) sSgOursFrom = null;", ""]
    // mutant: ["Save As misses a typed extension", "bool there = ExistsOrig(CloudedSaveGuardCore.Bare(saveName));", "bool there = ExistsOrig(saveName);"]
    // mutant: ["the new-town save misses a typed extension", "if (!ExistsOrig(CloudedSaveGuardCore.Bare(fileName))) return false;", "if (!ExistsOrig(fileName)) return false;"]
    // mutant: ["the Passport save misses a typed extension", "return ExistsOrig(CloudedSaveGuardCore.Bare(fileName)) &&", "return ExistsOrig(fileName) &&"]
    // mutant: ["a world quit keeps the lots of the old town", "sSgPrePaged.Clear(); sSgPassport = false;", "sSgPassport = false;"]
    // mutant: ["a world quit keeps the kept names", "SepKept.Reset(); ", ""]
    // docs/1061: a save with a lot that cannot be loaded back is written after a full copy of the old save and the player is warned.
    public static partial class Fixes
    {
        static void ApplySeparateSave()
        {
            // also without the switch while the save guard is armed: a refused write must have a new name to go to (SeparateSaveHook)
            // mutant: ["no new name while the guard can refuse", "!Instantiator.kCloudedSeparateSave && !sCbSaveHooked", "!Instantiator.kCloudedSeparateSave"]
            if (!Instantiator.kCloudedSeparateSave && !sCbSaveHooked) { ShortcutLog("separatesave: off (kCloudedSeparateSave, no save guard)"); return; }
            MethodInfo nameExists = typeof(OptionsModel).GetMethod("SaveFileNameExists", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, new Type[] { typeof(string) }, null);
            CloudedSaveGuardCore.Separate = nameExists != null
                && Patch(typeof(OptionsModel), "SaveGameSynchronous", new Type[] { typeof(bool), typeof(bool) }, typeof(SeparateSaveHook), "SaveHook", "SaveOrig");
            if (CloudedSaveGuardCore.Separate && !Patch(typeof(OptionsModel), "SaveFileNameExists", new Type[] { typeof(string) }, typeof(SaveExistsHook), "ExistsHook", "ExistsOrig"))
                ShortcutLog("separatesave: ERROR Save As over an existing save is not guarded");
            if (CloudedSaveGuardCore.Separate && !Patch(typeof(LiveModeState), "SaveFileNameExists", new Type[] { typeof(string) }, typeof(LiveExistsHook), "ExistsHook", "ExistsOrig"))
                ShortcutLog("separatesave: ERROR the first save in a new town is not guarded over an existing save");
            if (CloudedSaveGuardCore.Separate && !Patch(typeof(Sims3.Gameplay.Passport.PassportWizardModel), "SaveFileNameExists", new Type[] { typeof(string) }, typeof(PassportExistsHook), "ExistsHook", "ExistsOrig"))
                ShortcutLog("separatesave: ERROR the Passport save is not guarded over an existing save");
            if (CloudedSaveGuardCore.Separate && !Patch(typeof(GameUtils), "DeleteSaveFile", new Type[] { typeof(string) }, typeof(DeleteHook), "Hook", "Orig"))
                ShortcutLog("separatesave: ERROR a kept name stays refused when EA's delete leaves the file");
            sSgUpload = typeof(Sims3.Gameplay.Passport.Passport).GetField("mUploadSim", BindingFlags.Static | BindingFlags.NonPublic);
            if (CloudedSaveGuardCore.Separate && (sSgUpload == null || !Patch(typeof(Sims3.Gameplay.Passport.PassportWizardModel), "SaveAndEnd", new Type[0], typeof(PassportEndHook), "EndHook", "EndOrig")
                || !Patch(typeof(Sims3.Gameplay.Passport.Passport), "OnPassportErrorNotify", new Type[] { typeof(uint) }, typeof(PassportErrorHook), "ErrorHook", "ErrorOrig")))
                ShortcutLog("separatesave: ERROR a failed Passport upload does not end the freeze, the sweep does");
            ShortcutLog("separatesave: " + (CloudedSaveGuardCore.Separate ? (Instantiator.kCloudedSeparateSave ? "on" : "on (save guard)") : "ERROR not armed, the save guard keeps its old rule"));
        }

        static readonly List<ulong> sSgPrePaged = new List<ulong>();   // paged in before the delete: clouded again after the save
        static FieldInfo sSgUpload;   // Passport.mUploadSim: null = no upload; non-null can be a failed one, EA never clears it
        static bool sSgUploadFailed;   // our own flag: a later EA Notify still reads the field, so it is not cleared
        static bool SgUploading() { return sSgUpload != null && !sSgUploadFailed && sSgUpload.GetValue(null) != null; }
        static bool sSgPassport;   // a Passport replace was allowed, its save is still to come
        static void SgSepReset() { sSgPrePaged.Clear(); sSgPassport = false; SepKept.Reset(); sSgOursFrom = sSgOurs = null; sSgOursLots = null; sSgReplaceName = sSgReplacedOld = null; }   // world quit: those lots are gone

        // EA is about to delete the save of this name: copy it first when a lot would be missing from the next one. True = the copy
        // failed, keep the file (the write then goes to a new name).
        // The freeze stays on when the file goes, so no lot goes out again before the write; SgPreEnd ends it.
        // mutant: ["a dropped Save As deletes with the save hooks off", "if (SbLate()) { SbTellLate(); return true; }   // also with CbLive false", ""]
        static bool SgBeforeDelete(string name)
        {
            if (SbLate()) { SbTellLate(); return true; }   // also with CbLive false
            if (!sCbSaveHooked || !CbLive()) return false;
            bool keep = true;   // a throw or a save still running keeps the file
            // EA deletes before it sets SaveName: destroyed here by a trip, it must not owe the current name
            if (SbBusy()) SbWait("save as", System.Environment.TickCount, false, null);
            if (SbLate()) { SbTellLate(); return true; }   // the write is refused: EA must not delete the file either
            if (!SbBusy())
            {
                try
                {
                    int copy;
                    List<ulong> lots = SgCopyFirst(name, out copy);
                    keep = copy < 0;
                    if (!keep && lots.Count > 0)
                    {
                        SgCopyTell(lots, name, null, false, null);
                        SaveRun.SepCopy(Simulator.CurrentTask.Value, true, false);
                    }
                }
                finally { if (keep) SgPreEnd(false); }
            }
            ShortcutLog("separatesave: before the delete of an existing save: " + (keep ? "no copy, the file is kept" : "goes on"));
            if (keep) SgNotice(CloudedSaveGuardCore.SepKeptNotice(name, SgLotNames(SgOutChecked())));
            else { sSgReplaceName = name; sSgReplaceTask = Simulator.CurrentTask.Value; }
            return keep;
        }
        // docs/1071: EA deletes the replaced save before it writes the new one. That delete, and only that one (same task and name as
        // the question above; the menu's delete stays a delete), renames the save to a .keep name instead.
        static string sSgReplaceName, sSgReplacedOld;
        static ulong sSgReplaceTask, sSgReplacedTask;   // Replaced: the Save As that owns it, 0 = the next save (another task)
        // true = renamed, EA's delete is not run
        // mutant: ["the menu delete is turned into a rename", "|| sSgReplaceTask != Simulator.CurrentTask.Value ", ""]
        // mutant: ["a failed rename takes no copy", "r = SgKeepOld(name, 19);", ""]
        static bool SgReplaceDelete(string name)
        {
            if (sSgReplaceName == null || sSgReplaceTask != Simulator.CurrentTask.Value || !SgSameName(name, sSgReplaceName)) return false;
            sSgReplaceName = null;
            int r = SgKeepOld(name, 25);
            bool renamed = r == 1;
            // mutant: ["a split save is copied over its own answer", "&& r != 2 && r != 4", "&& r != 2"]
            if (!renamed && r != 2 && r != 4) r = SgKeepOld(name, 19);
            if (r == 2) return false;   // no such save
            if (r == 1)
            {
                sSgReplacedOld = CloudedSaveGuardCore.Bare(name);
                SbNoteWrite("*" + sSgReplacedOld);   // a quit or crash before the write: the next world says where the old save is
                // task 0: only a write of this name, or an end with no write, takes it
                sSgReplacedTask = SaveRun.SepIn(Simulator.CurrentTask.Value) ? Simulator.CurrentTask.Value : 0;
                return renamed;
            }
            // no copy, no delete: the write goes under a new name, which SaveHook tells. A save from another task is refused by its name
            // mutant: ["no copy still deletes", "return true;   // the old save stays", "return false;"]
            // mutant: ["a later save writes over the file that has no copy", "SepKept.Keep(name, Sims3.UI.Responder.Instance.OptionsModel.SaveName);   // another task", ";"]
            if (!SaveRun.SepKeepOld(Simulator.CurrentTask.Value))
                SepKept.Keep(name, Sims3.UI.Responder.Instance.OptionsModel.SaveName);   // another task
            return true;   // the old save stays
        }
        static int SgKeepOld(string name, int op)
        {
            // an older asi has no KeepFrom or op: counts as no copy
            // mutant: ["a missing native call aborts the save", "catch (Exception) { return -1; }   // older asi", "// older asi"]
            try
            {
                int r = CloudedIc.KeepFrom(CloudedSaveGuardCore.Bare(name) + ".sims3") == 1 ? CloudedIc.Carry(op, 0, 0) : -1;
                if (r == 4) SgSplit(name);
                return r;
            }
            catch (ResetException) { throw; }
            catch (Exception) { return -1; }   // older asi
        }
        // the write after a replace: it failed = say where the old save is. Told or done once.
        // mutant: ["a failed replace is silent", "if (!saved) SgNotice", "if (false) SgNotice"]
        // Under SaveHook this result is not final (a refused write is retried): SaveHook tells it
        // mutant: ["a refused inner write is told before the retry", "if (!SaveRun.SepIn(Simulator.CurrentTask.Value) || sSgReplacedTask == 0) ", ""]
        static uint SgReplaced(uint r, bool travel, string wrote)
        {
            int kept = 0;
            try { kept = CloudedIc.Carry(26, 0, 0); } catch (Exception) { }   // older asi
            if (kept >= 1 && kept <= 4)
            {
                string folder = "";
                try { for (int i = 0, c; i < 260 && (c = CloudedIc.Carry(27, (uint)i, 0)) > 0; i++) folder += (char)c; } catch (Exception) { }
                SgNotice(CloudedSaveGuardCore.OldSaveNotice(CloudedSaveGuardCore.Bare(wrote), kept, folder));
            }
            if (r == 0 && !travel) SbNoteUnmark(CloudedSaveGuardCore.Bare(wrote));   // any route: an earlier failed save of this name is over
            if (!SaveRun.SepIn(Simulator.CurrentTask.Value) || sSgReplacedTask == 0) SgReplacedDone(r == 0, travel ? "" : wrote);
            return r;
        }
        // wrote: the finished save's name; "" = not known, takes its own task's mark only; null = the replace's write never comes
        static void SgReplacedDone(bool saved, string wrote = null)
        {
            // mutant: ["another save takes the notice", "sSgReplacedTask != Simulator.CurrentTask.Value)", "false)"]
        // mutant: ["another save takes a task 0 mark", "wrote != null && !SgSameName(wrote, sSgReplacedOld)", "false"]
            if (sSgReplacedOld == null) return;
            if (sSgReplacedTask == 0 ? wrote != null && !SgSameName(wrote, sSgReplacedOld) : sSgReplacedTask != Simulator.CurrentTask.Value) return;
            if (!saved) SgNotice(CloudedSaveGuardCore.ReplaceFailedNotice(sSgReplacedOld));
            else SbNoteUnmark(sSgReplacedOld);   // a failed write keeps it: a closing world shows no warning
            sSgReplacedOld = null;
        }
        // mutant: ["a late owner takes the newer save's paged lots", "if (SbLate() && (SbBusy() || SbLent())) return;", ""]
        static void SgPreEnd(bool saved)
        {
            if (SbLate() && (SbBusy() || SbLent())) return;   // a newer save runs: the list and the freeze are its to end; alone, we end them
            sSgPassport = false;
            if (!SbBusy()) SaveThaw();
            if (sSgPrePaged.Count == 0) return;
            List<ulong> l = new List<ulong>(sSgPrePaged); sSgPrePaged.Clear();
            sScLots = l.Count;
            try { ScAfterSave(l, false, saved ? 0u : 1u, 0); } catch (Exception x) { ShortcutLog("separatesave: re-cloud after the save threw " + x.GetType().Name); }
        }

        // Rule 12-27 (never stop the player): before EA writes over a save, lots out, short or without scripts get a full copy of it.
        // The copy fails: the old save is left alone and the game goes to a new name, which stays ours so each autosave reuses it.
        static string sSgOursFrom, sSgOurs;
        static List<ulong> sSgOursLots;   // the lots already missing in sSgOurs as this session last wrote it
        static ulong sSbCancelledBy;   // the task whose name dialog was cancelled: nothing failed. Another save's cancel is not ours
        static List<ulong> SgMissing()
        {
            List<ulong> lots = new List<ulong>(SgOut());
            foreach (ulong id in sSgNoScript.Keys) if (!lots.Contains(id)) lots.Add(id);
            foreach (SgEntry e in sSgShort) if (!lots.Contains(e.Id)) lots.Add(e.Id);
            return lots;
        }
        // our own file may be written over without a copy: only missing lots it is already without
        // mutant: ["our own file is written over whatever it holds", "return sSgOursLots != null && lots.TrueForAll", "return true || lots.TrueForAll"]
        static bool SgNothingLost(List<ulong> lots) { return sSgOursLots != null && lots.TrueForAll(sSgOursLots.Contains); }
        // the damaged lots after one settle pass; copy: 0 = nothing to copy or no file, 1 = copied now, -1 = failed, -2 = threw, the list is unknown
        static List<ulong> SgCopyFirst(string file, out int copy)
        {
            copy = 0;
            List<ulong> lots = new List<ulong>();
            if (!sCbSaveHooked || !CbLive()) return lots;
            // test only (saveguard-nopagein): this pass would page every lot in before the save that must leave them out. Under any other
            // name the arm changes nothing here, and SgSampleWrite refuses the write
            // mutant: ["a sample save pages its lots in", "if (sSgNoPageIn && CloudedSaveGuardCore.Bare(file).StartsWith(\"Repro-\", StringComparison.Ordinal)) return lots;", ""]
            if (sSgNoPageIn && CloudedSaveGuardCore.Bare(file).StartsWith("Repro-", StringComparison.Ordinal)) return lots;
            int token = SaveGate.Enter(System.Environment.TickCount);
            try
            {
                int held = SaveRun.Hold();
                try
                {
                    SaveFreeze("copy first"); sSbPassN = 0; SgBegin();
                    bool settled;
                    SaveBarrierCore.Settle(delegate { return SbPass(false, sSgPrePaged); }, out settled);
                    lots.AddRange(SgMissing());
                    string name = "|" + CloudedSaveGuardCore.Bare(file).ToLowerInvariant() + "|", m = null;
                    // mutant: ["a copied lot is copied again at every save", "lots.Exists(o => !SgHasCopy(o, name))", "lots.Count > 0"]
                    if (lots.Exists(o => !SgHasCopy(o, name)))
                    {
                        // mutant: ["a failed copy reads as made", "copy = r == 1 ? 1 : r == 2 ? 0 : -1;", "copy = 1;"]
                        int r = CloudedIc.KeepFrom(CloudedSaveGuardCore.Bare(file) + ".sims3") == 1 ? CloudedIc.Carry(19, 0, 0) : -1;
                        copy = r == 1 ? 1 : r == 2 ? 0 : -1;
                        if (copy == 1) foreach (ulong o in lots) SgMarkCopied(o, name);
                        string l = "save-guard: " + (copy < 0 ? "ERROR " : "") + "copy first, lots=" + lots.Count + " result=" + r;
                        ShortcutLog(l); DiagLine(l);
                    }
                }
                finally { SaveRun.Back(held); }
            }
            catch (ResetException) { throw; }
            catch (Exception x) { copy = -2; ShortcutLog("save-guard: ERROR copy first threw " + x.GetType().Name); }   // unknown state: protect the old save
            finally { SaveGate.Leave(token); }
            return lots;
        }
        // before a write over that save: 1 = copied, else renamed to its .keep- name; 2 = no such file; -1 = neither
        static int SgKeepFirst(string from)
        {
            int token = SaveGate.Enter(System.Environment.TickCount);
            try
            {
                int held = SaveRun.Hold();
                try
                {
                    string file = CloudedSaveGuardCore.Bare(from) + ".sims3";
                    // mutant: ["the old save is not copied before the write over it", "int c = SbKeepOld(file, 0);", "int c = -1;"]
                    int c = SbKeepOld(file, 0);
                    // mutant: ["a failed copy does not set the old save aside", "c == -1 ? SbKeepOld(file, 1) : c", "c"]
                    return c == -1 ? SbKeepOld(file, 1) : c;
                }
                finally { SaveRun.Back(held); }
            }
            finally { SaveGate.Leave(token); }
        }
        static void SgWrittenOver(string name) { if (SgSameName(name, sSgOurs)) sSgOursLots = null; if (SgSameName(name, sSgOursFrom)) sSgOursFrom = null; }   // that name is the player's save again: no redirect
        static bool SgHasCopy(ulong id, string name)
        {
            string m;
            if (sSgOutKept.TryGetValue(id, out m) && m.Contains(name) || sSgNoScriptKept.TryGetValue(id, out m) && m.Contains(name)) return true;
            return sSgShort.Exists(e => e.Id == id && e.Kept != null && e.Kept.Contains(name));
        }
        static bool SgSameName(string a, string b) { return a != null && b != null && string.Equals(CloudedSaveGuardCore.Bare(a), CloudedSaveGuardCore.Bare(b), StringComparison.OrdinalIgnoreCase); }

        static FieldInfo sSgUiOff;   // OptionsModel.mUIDisableSave, private
        static bool sSgUiOffAsked;
        static bool SgSaveRefused(OptionsModel m)
        {
            if (!sSgUiOffAsked)
            {
                sSgUiOffAsked = true;
                sSgUiOff = typeof(OptionsModel).GetField("mUIDisableSave", BindingFlags.Instance | BindingFlags.NonPublic);
                if (sSgUiOff == null) ShortcutLog("separatesave: ERROR no OptionsModel.mUIDisableSave, read as not refused");
            }
            string why;
            return Sims3.Gameplay.Gameflow.Singleton.IsSaveDisabled(out why) || UIManager.GetModalWindow() != null || ScreenGrabController.InProgress
                || sSgUiOff != null && (bool)sSgUiOff.GetValue(m);
        }

        // The refused save's own dialog or screen capture can still be open, and EA would refuse the second write for it.
        static int sSgRetryMs = 10000;
        static int SgRetryWait(OptionsModel m)
        {
            int t0 = System.Environment.TickCount;
            // mutant: ["the retry does not wait", "while (SgSaveRefused(m) &&", "while (false &&"]
            // mutant: ["the retry waits for ever", "&& System.Environment.TickCount - t0 < sSgRetryMs", ""]
            while (SgSaveRefused(m) && !SbLate() && System.Environment.TickCount - t0 < sSgRetryMs && Simulator.CheckYieldingContext(false)) SaveSleep(0);
            return System.Environment.TickCount - t0;
        }

        public class SeparateSaveHook
        {
            public bool SaveHook(bool forceUseSaveName, bool forceSaveAs)
            {
                ulong task = Simulator.CurrentTask.Value;
                OptionsModel m = (OptionsModel)(object)this;
                string want = forceSaveAs ? null : SbTarget(forceUseSaveName);   // as asked, before any wait
                bool mine, sync = true;
                string back = SbLend(m, want, ref sync, ref forceUseSaveName, out mine);
                bool saved = false;
                try
                {
                // after the wait: before it SaveName can be the owner's temporary name, and EA reads it now
                string old = m.SaveName, name = null;
                SaveRun.SepBegin(task);
                CloudedSaveGuardCore.OldSplit = false;
                if (sSgRedone == task) sSgRedone = 0;
                bool pre = true, failed = false;
                SaveRun run = null;
                List<ulong> lots = null;
                string over = null, fresh = null, typed = null; bool copied = false;
                try
                {
                    // Save As names its file later, and over an existing one SgBeforeDelete guards it
                    if (!forceSaveAs && !SbBusy()) over = forceUseSaveName || string.IsNullOrEmpty(GameStates.LoadFileName) ? old : GameStates.LoadFileName;
                    if (!string.IsNullOrEmpty(over))
                    {
                        bool ours = SgSameName(over, sSgOursFrom) || SgSameName(over, sSgOurs);
                        int copy;
                        lots = SgCopyFirst(ours ? sSgOurs : over, out copy);
                        failed = copy < 0; copied = copy == 1;
                        // mutant: ["a throw reads as nothing lost", "copy == -1 && SgNothingLost", "SgNothingLost"]
                        if (ours && (copy >= 0 || copy == -1 && SgNothingLost(lots))) fresh = sSgOurs;
                        // mutant: ["a failed copy still writes the old name", "else if (copy < 0) fresh", "else if (false) fresh"]
                        else if (copy < 0) fresh = CloudedSaveGuardCore.SepNameIn(over, CnAny);
                        SaveRun.SepCopy(task, copy == 1 || fresh != null, fresh != null);
                        // mutant: ["the first new name is not checked at the write", "if (fresh != null && fresh != sSgOurs) SaveRun.SepFresh(task);", ""]
                        if (fresh != null && fresh != sSgOurs) SaveRun.SepFresh(task);
                        // mutant: ["a late owner renames under the newer save", "if (SbLate()) return false;", ""]
                        if (SbLate()) SbTellLate();
                        if (SbLate()) return false;   // hung past SbWait's ceiling: writes nothing now
                        if (fresh != null) { SbSet(m, fresh + ".sims3"); forceUseSaveName = true; }
                    }
                    string before = m.SaveName;
                    // EA's own test at its entry, no yield in between: it refuses before the name dialog could open
                    // mutant: ["a refusal before the dialog reads as a cancel", "bool refused = SgSaveRefused(m);", "bool refused = false;"]
                    // mutant: ["the UI-disabled save reads as a cancel", "|| sSgUiOff != null && (bool)sSgUiOff.GetValue(m)", ""]
                    bool refused = SgSaveRefused(m);
                    saved = SaveOrig(forceUseSaveName, forceSaveAs); pre = false;
                    // EA's SaveGameSynchronous (IL the same in 1.67 and 1.69) opens the name dialog only if SaveName is empty or forceSaveAs:
                    //   SaveName set, not forceSaveAs     no dialog, set_SaveName(the same string)  not saved = failure
                    //   empty or forceSaveAs, cancelled   SaveName untouched                        cancel
                    //   empty or forceSaveAs, accepted    set_SaveName(name + ".sims3", a new one)  not saved = failure
                    //   refused at entry, no dialog       SaveName untouched                        failure
                    // A cancel of EA's clipboard or disaster question, before the name, reads as a failure: in doubt it is one
                    // mutant: ["a failed write with no loaded file reads as a cancel", "string.IsNullOrEmpty(before))", "string.IsNullOrEmpty(GameStates.LoadFileName))"]
                    // mutant: ["a cancel is not seen", "object.ReferenceEquals(before, m.SaveName)) sSbCancelledBy", "false) sSbCancelledBy"]
                    if (!saved && !refused && (forceSaveAs || string.IsNullOrEmpty(before)) && object.ReferenceEquals(before, m.SaveName)) sSbCancelledBy = task;
                }
                finally
                {
                    run = SaveRun.SepTake(task);
                    // EA's delete runs inside SaveOrig: a "No" at "replace?" must not leave the name for a later delete of this task
                    // mutant: ["a refused replace turns a later delete into a rename", "if (sSgReplaceTask == task) sSgReplaceName = null;", ""]
                    if (sSgReplaceTask == task) sSgReplaceName = null;
                    // final here, unless the retry below follows
                    if (saved || run == null || !run.sSgKeepOld || CloudedSaveGuardCore.WorldChange(GameStates.IsTravelling, GameStates.WorldMoveRequested ? GameStates.MovingWorldName : null)) SgReplacedDone(saved, "");
                    if (forceSaveAs) typed = m.SaveName;   // the name the player typed, before it is put back
                    // mutant: ["a late owner restores its old name", "if (!SbLate())   // the name", "if (true)   // the name"]
                    if (!SbLate())   // the name is this save's
                    {
                        if (!saved && (forceSaveAs || fresh != null || run != null && run.sSgKeepOld)) m.SaveName = old;   // EA has set the name of a save that was kept or not written
                        m.SaveName = SepKept.Restore(m.SaveName);   // the player never agreed to replace that file
                    }
                    if (pre || sSbWhy == "save as" || sSbWhy == "copy first" || sSgPrePaged.Count > 0) SgPreEnd(saved);
                }
                if (saved && lots != null) SgCopyTell(lots, over, fresh, failed, run);
                // mutant: ["a lot the write brought back still counts as missing", "lots.FindAll(SgMissing().Contains)", "lots"]
                if (saved && fresh != null) sSgOursLots = lots.FindAll(SgMissing().Contains);
                // the copy and then the write both failed (disk full): the retry below is not reached, so told here
                // mutant: ["a failed copy and write say nothing", "SgNotice(SaveRun.MoveTake(task) ? CloudedSaveGuardCore.MoveFailedNotice(CnThere(over), run != null && run.sSgCopied) : CloudedSaveGuardCore.kSepFailed);", "SaveRun.MoveTake(task);"]
                // mutant: ["a failed copy and write stop the town move", "SgNotice(SaveRun.MoveTake(task) ? CloudedSaveGuardCore.MoveFailedNotice(CnThere(over), run != null && run.sSgCopied) :", "SgNotice("]
                // a late save SbRun already listed again is told: no failure beside it
                // mutant: ["a late save listed again is also told as failed", "&& !(SbLate() && sSbRelisted == task)", ""]
                if (!saved && failed && !(SbLate() && sSbRelisted == task) && (run == null || !run.sSgKeepOld)) SgNotice(SaveRun.MoveTake(task) ? CloudedSaveGuardCore.MoveFailedNotice(CnThere(over), run != null && run.sSgCopied) : CloudedSaveGuardCore.kSepFailed);   // a town move goes ahead unsaved
                // the write itself failed (disk full, the copy may stand): the move takes the household from memory (docs/handoff/save-separate-1228.md)
                // mutant: ["a failed write stops the town move", "&& SaveRun.MoveTake(task)) SgNotice", "&& false) SgNotice"]
                // mutant: ["a refused write under a kept name reads as final", "else if (!saved && (run == null || !run.sSgKeepOld) &&", "else if (!saved &&"]
                else if (!saved && (run == null || !run.sSgKeepOld) && SaveRun.MoveTake(task)) SgNotice(CloudedSaveGuardCore.MoveFailedNotice(!string.IsNullOrEmpty(over) && CnThere(over), copied || run != null && run.sSgCopied));
                // refused, and this owner was given up on (SbLate): no retry below, so told here
                // mutant: ["a late refused save says nothing", "if (!saved && run != null && run.sSgKeepOld && SbLate() && sSbRelisted != task)", "if (false)"]
                if (!saved && run != null && run.sSgKeepOld && SbLate() && sSbRelisted != task) SgNotice(CloudedSaveGuardCore.kSepFailed);
                // the old file has to stay (kept name, no copy, a failed copy): written under a new name, without asking
                // mutant: ["a kept file refuses the save", "SbLate() || run == null || !run.sSgKeepOld", "SbLate() || run == null || true"]
                // mutant: ["a late owner writes again", "saved || SbLate() ||", "saved ||"]
                if (saved || SbLate() || run == null || !run.sSgKeepOld || (sSgMoveRedo != 0 && sSgMoveRedo == task)) return saved;
                // no new name can follow a world change: a Sim not put back is still told
                // mutant: ["a world change drops the Sim", "if (run.sSgSimOut != null) SgNotice(Cl", "if (false) SgNotice(Cl"]
                if (CloudedSaveGuardCore.WorldChange(GameStates.IsTravelling, GameStates.WorldMoveRequested ? GameStates.MovingWorldName : null))
                {
                    if (run.sSgSimOut != null) SgNotice(CloudedSaveGuardCore.SimStays(run.sSgSimOut));
                    return saved;
                }
                // EA writes the loaded save's name unless told to use SaveName
                // mutant: ["save as names the new file after the old one", "forceSaveAs && !string.IsNullOrEmpty(typed) ? typed :", ""]
                string from = forceSaveAs && !string.IsNullOrEmpty(typed) ? typed :
                    forceUseSaveName || forceSaveAs || string.IsNullOrEmpty(GameStates.LoadFileName) ? old : GameStates.LoadFileName;
                int waited;
                // a world quit in the wait resets the task: the replaced state is settled and the thaw still runs
                // mutant: ["a reset in the wait keeps the freeze", "SgReplacedDone(false, \"\"); SgPreEnd(false); throw;", "throw;"]
                try { waited = SgRetryWait(m); }
                catch (ResetException) { SgReplacedDone(false, ""); SgPreEnd(false); throw; }
                // mutant: ["an owner given up on in the wait writes", "if (SbLate() || CloudedSaveGuardCore.WorldChange(GameStates.IsTravelling, GameStates.WorldMoveRequested ? GameStates.MovingWorldName : null)) { DiagLine", "if (false) { DiagLine"]
                if (SbLate() || CloudedSaveGuardCore.WorldChange(GameStates.IsTravelling, GameStates.WorldMoveRequested ? GameStates.MovingWorldName : null)) { DiagLine("separatesave: ERROR not written, given up in the wait, waited=" + waited); SgReplacedDone(false, ""); SgNotice(CloudedSaveGuardCore.kSepFailed); return false; }
                List<ulong> missing = null;
                // a town move is never stopped for its save: saved under a new name, else it goes ahead unsaved with the notice
                bool move = SgSaveKind() == CloudedSaveGuardCore.kMove;
                // never the name that was just refused, nor one found taken at its write
                List<string> tried = new List<string>();
                // mutant: ["the first taken name is tried again", "if (run.sSgTaken && fresh != null) tried.Add(fresh);", ""]
                if (run.sSgTaken && fresh != null) tried.Add(fresh);
                // mutant: ["our own refused save is written again", "bool reuse = !SgSameName(fresh, sSgOurs) && !SgSameName(from, sSgOurs);", "bool reuse = true;"]
                bool reuse = !SgSameName(fresh, sSgOurs) && !SgSameName(from, sSgOurs);
                SaveRun second = null;
                // shortcut: 3 taken names in a row give up; SepName itself has 99
                // mutant: ["one taken name ends the retry", "i < 3; i++)", "i < 1; i++)"]
                for (int i = 0; i < 3; i++)
                {
                    name = null;
                    try { missing = SgMissing();   // ours again if nothing is lost by it, else a free name (not EA's test: hooked)
                        name = reuse && (SgSameName(from, sSgOursFrom) || SgSameName(from, sSgOurs)) && SgNothingLost(missing) ? sSgOurs : CloudedSaveGuardCore.SepNameIn(from, add => { foreach (string t in tried) add(t); return CnAny(add); }); }
                    catch (Exception x) { ShortcutLog("separatesave: ERROR name test threw " + x.GetType().Name); }
                    if (name == null) break;
                    // mutant: ["a failed late retry restores its old name", "!saved && !SbLate()) m", "!saved) m"]
                    try
                    {
                        SaveRun.SepBegin(task);
                        SaveRun.SepCopy(task, true, true);
                        // mutant: ["the retry's new name is not checked at the write", "if (!SgSameName(name, sSgOurs)) SaveRun.SepFresh(task);", ""]
                        if (!SgSameName(name, sSgOurs)) SaveRun.SepFresh(task);
                        SaveRun.SepSaid(task, run.sSgSaid);
                        SbSet(m, name + ".sims3");   // as EA's own Save As sets it
                        saved = SaveOrig(true, false);
                    }
                    finally { second = SaveRun.SepTake(task); if (!saved && !SbLate()) m.SaveName = SepKept.Restore(old); }
                    if (saved || SbLate() || second == null || !second.sSgTaken) break;
                    // mutant: ["a name just found taken is tried again", "tried.Add(name);", ";"]
                    tried.Add(name);
                }
                // mutant: ["a move stays cancelled after its save under a new name", "if (move) SaveRun.MoveTake(task);", ""]
                if (move) SaveRun.MoveTake(task);
                SgPreEnd(saved);
                string rl = "separatesave: " + (saved ? "written under a new name" : "ERROR not written") + " waited=" + waited;
                ShortcutLog(rl); DiagLine(rl);
                if (saved) { sSgOursFrom = CloudedSaveGuardCore.Bare(from); sSgOurs = name; sSgOursLots = missing.FindAll(SgMissing().Contains); }
                // a Sim not put back (SbNewName) and the new name: one notice
                // mutant: ["the new name is told without the Sim", "run.sSgSimOut != null && !second.sSgWarned ? run.sSgSimOut", "false ? run.sSgSimOut"]
                // mutant: ["a Sim is lost from the notice of a save with nowhere to go", "kept == -1 && run.sSgSimOut != null", "false"]
                // mutant: ["a warned retry adds a contrary notice", "&& !second.sSgWarned", ""]
                if (saved)
                {
                    // mutant: ["the move's second try claims a failed copy", "run.sSgMoveFailed ? CloudedSaveGuardCore.MoveNewNameNotice(name) :", ""]
                    string said = run.sSgMoveFailed ? CloudedSaveGuardCore.MoveNewNameNotice(name) : CloudedSaveGuardCore.CopyNewNameNotice(SgLotNames(SgOutChecked()), name);
                    SgNotice(run.sSgSimOut != null && !second.sSgWarned ? run.sSgSimOut + " could not be put back in the world. " + said + " Nobody was removed." : said);
                    return true;
                }
                if (SbLate()) { SbTellLate(); return false; }
                // no new name could be written either: over the old save, copied or set aside first
                // mutant: ["the old save is moved though EA refuses to save", "SgSaveRefused(m) || string", "string"]
                int kept = SgSaveRefused(m) || string.IsNullOrEmpty(from) ? -1 : SgKeepFirst(from);
                // mutant: ["written over with no copy", "if (kept == -1) {", "if (false) {"]
                // a split old save (4) has files that may have no copy: a new name first, as after a failed copy; written over only if none can be had
                // mutant: ["a split old save is written over", "if (kept == 4 && !move && SbListLost()) kept = -1;", ""]
                if (kept == 4 && !move && SbListLost()) kept = -1;
                // a town move goes ahead unsaved: told as that, not as a plain failure
                // mutant: ["a move without its save is told as a plain failure", "SgNotice(move ? CloudedSaveGuardCore.MoveFailedNotice(CnThere(from), copied || run.sSgCopied) : CloudedSaveGuardCore.kSepFailed);", "SgNotice(CloudedSaveGuardCore.kSepFailed);"]
                // mutant: ["a move without its save is told as a plain failure", "move ? CloudedSaveGuardCore.MoveFailedNotice(CnThere(from), copied || run.sSgCopied) : CloudedSaveGuardCore.kSepFailed); return false; }", "CloudedSaveGuardCore.kSepFailed); return false; }"]
                // no copy and no setting aside: writing over would leave no good save of this name. Every free name just failed too, so it is
                // listed and tried under a new name once more (SbListLost; never from the worker's own write, so never endlessly)
                // mutant: ["a save with nowhere to go is not tried again", "move || !SbListLost()", "true"]
                // a Sim a retry could not put back before its write failed: on that write's own state
                if (kept == -1 && run.sSgSimOut == null && second != null) run.sSgSimOut = second.sSgSimOut;
                if (kept == -1 && run.sSgSimOut != null) SgNotice(CloudedSaveGuardCore.SimStays(run.sSgSimOut));
                if (kept == -1) { if (move || !SbListLost()) SgNotice(move ? CloudedSaveGuardCore.MoveFailedNotice(CnThere(from), copied || run.sSgCopied) : CloudedSaveGuardCore.kSepFailed); return false; }
                if (SbLate()) { SbTellLate(); return false; }
                SaveRun last = null;
                try
                {
                    sSgRedone = task;
                    SaveRun.SepBegin(task);
                    // mutant: ["the write over copies again", "SepCopy(task, true, true, true)", "SepCopy(task, true, true)"]
                    SaveRun.SepCopy(task, true, true, true);
                    SaveRun.SepSaid(task, run.sSgSaid);
                    // mutant: ["the write over goes to another name", "SbSet(m, CloudedSaveGuardCore.Bare(from) + \".sims3\");", ""]
                    SbSet(m, CloudedSaveGuardCore.Bare(from) + ".sims3");
                    saved = SaveOrig(true, false);
                }
                finally { last = SaveRun.SepTake(task); if (!saved && !SbLate()) m.SaveName = SepKept.Restore(old); SgPreEnd(saved); }
                // the write over runs SbRun again, which sets the move mark again: the move goes ahead whatever it wrote
                // mutant: ["a move stays cancelled after the write over failed", "if (move) SaveRun.MoveTake(task);   // the write over", ""]
                if (move) SaveRun.MoveTake(task);   // the write over
                ShortcutLog("separatesave: " + (saved ? "written over the old save, kept=" : "ERROR not written over either, kept=") + kept);
                // mutant: ["a save written over keeps its redirect", "if (saved) SgWrittenOver(from);", ""]
                if (saved) SgWrittenOver(from);
                // mutant: ["the write over drops the Sim", "if (run.sSgSimOut != null && (last", "if (false && (last"]
                // mutant: ["the write over warns of the Sim twice", "|| !last.sSgWarned", "|| true"]
                if (run.sSgSimOut == null && last != null) run.sSgSimOut = last.sSgSimOut;
                if (run.sSgSimOut != null && (last == null || !last.sSgWarned)) SgNotice(CloudedSaveGuardCore.SimStays(run.sSgSimOut));
                // mutant: ["the write over is not told", "!SbListLost(told + \" It is saved under a new name as soon as that is possible.\")) SgNotice(told);", "!SbListLost(told)) { }"]
                // mutant: ["the write over does not name the copy", "saved, kept == 1)", "saved, false)"]
                if (!saved && move) SgNotice(CloudedSaveGuardCore.MoveFailedNotice(CnThere(from), kept == 1 || copied || run.sSgCopied));
                else
                {
                    // the write over failed too: owed once under a new name, one notice that keeps where the old save is
                    // the worker's own write is not listed (SbListLost): it is told here
                    // mutant: ["a failed write over is never tried again", "if (saved || me", "if (true || me"]
                    // mutant: ["the worker's failed write over says nothing", "me != 0 && me == sSbTask.Value || ", ""]
                    string told = CloudedSaveGuardCore.OverNotice(SgLotNames(SgOutChecked()), CloudedSaveGuardCore.Bare(from), saved, kept == 1);
                    ulong me = Simulator.CurrentTask.Value;
                    if (saved || me != 0 && me == sSbTask.Value || !SbListLost(told + " It is saved under a new name as soon as that is possible.")) SgNotice(told);
                }
                return saved;
                }
                // a replaced save is told here, once the outcome is final: a failed new name can still be followed by the write over
                // mutant: ["a failed replace is never told", "SgReplacedDone(saved, \"\"); SbGiveBack", "SbGiveBack"]
                finally { SgReplacedDone(saved, ""); SbGiveBack(m, back, mine); }
            }
            public bool SaveOrig(bool forceUseSaveName, bool forceSaveAs) { return false; } // OptionsModel.SaveGameSynchronous(bool, bool)
        }

        static bool SgRestoredWhole(ulong id) { return !sSgNoScript.ContainsKey(id) && sSgShort.Exists(e => e.Id == id && e.Whole) && !sSgShort.Exists(e => e.Id == id && !e.Whole); }
        static void SgCopyTell(List<ulong> lots, string from, string fresh, bool failed, SaveRun run)
        {
            bool renamed = fresh != null && !SgSameName(fresh, sSgOurs);
            List<ulong> news = lots.FindAll(o => !sSgCopyTold.ContainsKey(o));
            if (renamed) { sSgOursFrom = CloudedSaveGuardCore.Bare(from); sSgOurs = fresh; }
            // another name than the player chose, or no copy: told at every such save (Rodney 2026-12-27)
            bool other = fresh != null && !SgSameName(fresh, from);
            // mutant: ["a lot is told at every save", "List<ulong> news = lots.FindAll(o => !sSgCopyTold.ContainsKey(o));", "List<ulong> news = lots;"]
            // mutant: ["the new name is not told", "if (other) SgNotice(", "if (false) SgNotice("]
            // mutant: ["a later save to the other name is silent", "other = fresh != null && !SgSameName(fresh, from)", "other = renamed"]
            // mutant: ["a failed copy of our own file is silent", "else if (failed &&", "else if (false &&"]
            // a wholly restored lot loaded: said as restored, never as "could not be loaded back"
            // mutant: ["a whole repair is named as damaged after the copy", "bad = news.FindAll(o => !SgRestoredWhole(o));", "bad = news;"]
            List<ulong> back = news.FindAll(SgRestoredWhole), bad = news.FindAll(o => !SgRestoredWhole(o));
            if (other) SgNotice(CloudedSaveGuardCore.CopyNewNameNotice(SgLotNames(lots.FindAll(o => !SgRestoredWhole(o))), fresh));
            else if (failed && (run == null || !run.sSgSaid.Contains(CloudedSaveGuardCore.kKeepFailed))) SgNotice(CloudedSaveGuardCore.kKeepFailed);
            else if (!failed && bad.Count > 0) SgNotice(CloudedSaveGuardCore.CopyNotice(SgLotNames(bad)));
            if (back.Count > 0) SgNotice(CloudedSaveGuardCore.RestoredSaveNotice(SgLotNames(back), !other && !failed));
            foreach (ulong o in news) sSgCopyTold[o] = true;
        }

        // EA asks this right before "replace?" and DeleteSaveFile. "Not there" skips both; the write itself is then refused (SbRun).
        public class SaveExistsHook
        {
            public static bool ExistsHook(string saveName)
            {
                bool there = ExistsOrig(CloudedSaveGuardCore.Bare(saveName));   // EA compares the typed name with names without extension
                if (!there || !SgBeforeDelete(saveName)) return there;
                SaveRun.SepKeepOld(Simulator.CurrentTask.Value);
                return false;
            }
            public static bool ExistsOrig(string saveName) { return false; } // OptionsModel.SaveFileNameExists(string)
        }

        // EA deletes a save only after the player's yes: from here on that name may be written, also when the file is still there
        public static class DeleteHook
        {
            public static bool Hook(string name) { SepKept.Agreed(name); SgWrittenOver(name); return SgReplaceDelete(name) || Orig(name); }   // agreed: no redirect
            public static bool Orig(string name) { return false; } // GameUtils.DeleteSaveFile(string)
        }

        // EA's two other "replace?" questions before a delete. They save later, in another task: SepKept refuses that write by its name.
        static bool SgKeepName(string name)
        {
            if (!SgBeforeDelete(name)) return false;
            SepKept.Keep(name, (SbLent() ? sSbReal : null) ?? Sims3.UI.Responder.Instance.OptionsModel.SaveName);
            return true;
        }
        public class LiveExistsHook
        {
            public bool ExistsHook(string fileName)
            {
                if (!ExistsOrig(CloudedSaveGuardCore.Bare(fileName))) return false;
                return !SgKeepName(fileName);
            }
            public bool ExistsOrig(string fileName) { return false; } // LiveModeState.SaveFileNameExists(string)
        }
        public class PassportExistsHook
        {
            public static bool ExistsHook(string fileName) { return ExistsOrig(CloudedSaveGuardCore.Bare(fileName)) && !SgKeepName(fileName) && (sSgPassport = true); }
            public static bool ExistsOrig(string fileName) { return false; } // PassportWizardModel.SaveFileNameExists(string)
        }
        // no upload started, or it failed: no save follows, so the freeze and the lots paged in for it end here
        public class PassportEndHook
        {
            public void EndHook() { sSgUploadFailed = false; try { EndOrig(); } finally { if (!SgUploading()) SgPassportEnd(); } }
            public void EndOrig() { } // PassportWizardModel.SaveAndEnd()
        }
        public class PassportErrorHook
        {
            public static void ErrorHook(uint error) { try { ErrorOrig(error); } finally { sSgUploadFailed = true; SgPassportEnd(); } }
            public static void ErrorOrig(uint error) { } // Passport.OnPassportErrorNotify(uint)
        }
        static void SgPassportEnd() { if (sSgPassport) { SgReplacedDone(false); SgPreEnd(false); } }   // no write follows
    }
}
