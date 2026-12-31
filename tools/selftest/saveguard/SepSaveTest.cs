// EA's save routes over an existing name (docs/1061) with the real hooks and the real head of SbRun (cut out by run.ts).
// Invariant: a file the hooks called "not there" is never written over.
using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.UI;
using Sims3.SimIFace;
using Ts3Fixes;

namespace Sims3.SimIFace { public class ResetException : Exception { } public struct ObjectGuid { public ulong Value; } public static class GameUtils { } public static class Simulator {  public static ObjectGuid CurrentTask; public static bool CheckYieldingContext(bool b) { return true; } public static object GetTask(ObjectGuid g) { return g.Value != 0 ? new object() : null; } } }
namespace Sims3.UI
{
    public static class TwoButtonDialog { public static bool Yes; public static bool Show(string a, string b, string c) { return Yes; } }
    public static class UIManager { public static object Modal; public static object GetModalWindow() { return Modal; } }
    public static class ScreenGrabController { public static bool InProgress; }
    public class Responder { public static Responder Instance = new Responder(); public OptionsModel OptionsModel = new OptionsModel(); }
}
namespace Sims3.Gameplay { public class Gameflow { public static Gameflow Singleton = new Gameflow(); public static bool Disabled; public bool IsSaveDisabled(out string why) { why = null; return Disabled; } } public class LiveModeState { } public static class GameStates { public static bool IsTravelling, WorldMoveRequested, IsEditTownState; public static string MovingWorldName, LoadFileName; } }
namespace Sims3.Gameplay.UI { public class OptionsModel { bool mUIDisableSave; public bool UiOff { get { return mUIDisableSave; } set { mUIDisableSave = value; } } public string SaveName = ""; public static bool SaveFileNameExists(string n) { return false; } } }
namespace Sims3.Gameplay.Passport { public class PassportWizardModel { } public class Passport { static object mUploadSim; public static void Set(object o) { mUploadSim = o; } } }

namespace Ts3Fixes
{
    static class Instantiator { public static bool kCloudedSeparateSave = true; }
    static class SaveGate { public const int kStaleMs = 60000, kUploadMs = 600000; public static int Enter(int t) { return 1; } public static void Leave(int t) { } public static bool Busy(int t) { return false; } public static bool Held() { return false; } public static void Reset() { } }
    static class SaveBarrierCore { public delegate bool Pass(); public static void Settle(Pass p, out bool settled) { p(); settled = true; } }

    public static class SepWorld
    {
        public static Dictionary<string, string> Files = new Dictionary<string, string>();
        public static string Typed, Forced;
        public static bool WriteFails, NewFails; public static bool Upload, PreThrow, AnyWay;   // AnyWay: every later rule of SbRun would write
        public static bool SimTold, Found;
        public static Action AfterAsk, AfterWrite, InSync, AfterRefuse;   // AfterRefuse: right after a locked old save refused the write
        public static bool Full;   // a write under a free name fails too
        public static bool Disk;   // every write fails on EA's own error; the copy before it was made
        public static bool Locked;   // a file that is there can be neither copied nor renamed
        public static HashSet<string> Folders = new HashSet<string>(); public static bool Unlisted;   // Unlisted: what appears is a folder EA does not list
        public static int Race;   // so many times another program makes the name right before it is written
        public static List<string> Writes = new List<string>();   // every name EA was asked to write
        static string Bare(string n) { n = n.ToLower(); return n.EndsWith(".sims3") ? n.Substring(0, n.Length - 6) : n; }
        public static bool There(string n) { return Files.ContainsKey(Bare(n)); }
        // EA's SaveFileNameExists: the listed names lose their extension, the asked name does not
        public static bool Exists(string n) { return Files.ContainsKey(n.ToLower()); }
        public static int Asked;
        public static bool DeleteFails, No;   // No: at "replace?"
        public static bool Delete(string n) { return !DeleteFails && Files.Remove(Bare(n)); }
        // EA: exists, "replace?" (yes), DeleteSaveFile
        static void Ask(bool there, string n) { if (there) { Asked++; if (!No) Fixes.DeleteHook.Hook(n); } if (AfterAsk != null) AfterAsk(); }
        static string Ext(string n) { return n.EndsWith(".sims3", StringComparison.OrdinalIgnoreCase) ? n : n + ".sims3"; }
        public static bool Sync(bool force, bool saveAs)
        {
            Fixes.AtSaveOrig();
            OptionsModel m = Sims3.UI.Responder.Instance.OptionsModel;
            if (Sims3.Gameplay.Gameflow.Disabled || Sims3.UI.UIManager.Modal != null || Sims3.UI.ScreenGrabController.InProgress || m.UiOff) return false;   // EA's refusals: no dialog
            if ((saveAs || m.SaveName == "") && Typed == null) return false;   // the name dialog, cancelled
            if (saveAs || m.SaveName == "") { string n = Typed; if (n.ToLower().EndsWith(".sims3")) n = n.Substring(0, n.Length - 6); Ask(Fixes.SaveExistsHook.ExistsHook(n), n); m.SaveName = n; }
            m.SaveName = Ext(m.SaveName);
            if (InSync != null) { Action a = InSync; InSync = null; a(); }
            if (WriteFails) return false;
            if (PreThrow) throw new InvalidOperationException();
            if (Fixes.Write(m.SaveName) != 0 || NewFails && m.SaveName.Contains(" - separate")) return false;   // the new name fails in the write, after SbRun
            Files[Bare(m.SaveName)] = "new"; if (AfterWrite != null) AfterWrite(); return true;
        }
        public static void Wizard() { Sims3.Gameplay.Passport.Passport.Set(null); Ask(Fixes.PassportExistsHook.ExistsHook(Typed), Typed); Forced = Typed; if (Upload) Sims3.Gameplay.Passport.Passport.Set("sim"); }
        public static void Live() { Ask(new Fixes.LiveExistsHook().ExistsHook(Typed), Typed); Forced = Typed; Later(); }
        public static bool Later() { Simulator.CurrentTask.Value++; Sims3.UI.Responder.Instance.OptionsModel.SaveName = Forced; return Save(false); }   // SaveWhenModalExits
        public static bool Save(bool saveAs) { try { return new Fixes.SeparateSaveHook().SaveHook(false, saveAs); } finally { Fixes.AtReturn(); } }
    }

    public static partial class Fixes
    {
        static bool sCbSaveHooked = true, sSaveBarrier, sBusy, sThrow;
        static string sSbWhy, sNotice;
        static int sSbPassN, sScLots, sReclouded, sFails, sN;
        static List<ulong> sOut = new List<ulong>();
        static bool sLive = true;
        static bool CbLive() { return sLive; }
        static bool SbBusy() { return sBusy; } static string sKind = "save"; static string SgSaveKind() { return sKind; }
        // the claim region itself is DisposeSpread.cs's (run.ts): owned at every SaveOrig as the worker sees it, given back on every exit
        public static void AtSaveOrig() { ObjectGuid me = Simulator.CurrentTask; Simulator.CurrentTask = new ObjectGuid { Value = 999 }; Ok(SbLent(), "SaveName is owned while EA saves"); Simulator.CurrentTask = me; }
        public static void AtReturn() { Ok(!sSbHeld && sSbReal == null, "the separate save gives SaveName back"); }
        static void SbWait(string k, int t, bool q, string asked) { } static string SbTarget(bool useSaveName) { return null; } static string SbAsked() { return null; } static string SgNoPageInTake(string k, string n) { return null; } static bool sSgNoPageIn;
        static ulong sSbRelisted; static bool SbQueueLater(string n, bool saveAs, bool newName) { return sCanList; } static Sims3.SimIFace.ObjectGuid sSbTask; static bool sCanList; static int sListed; static string sListTell; static bool SbListLost(string tell = null) { if (sCanList) { sListed++; sListTell = tell; } return sCanList; }
        static void SbQueue(string k, string asked) { sQueued++; if (sQueueEnds) sBusy = false; }
        static bool sQueueEnds;
        sealed class SgEntry { public ulong Id; public string Kept; public bool Whole; }
        static readonly List<SgEntry> sSgShort = new List<SgEntry>();
        static readonly Dictionary<ulong, string> sSgOutKept = new Dictionary<ulong, string>(), sSgNoScript = new Dictionary<ulong, string>(), sSgNoScriptKept = new Dictionary<ulong, string>();
        static List<ulong> SgOut() { return new List<ulong>(sOut); }
        static class CloudedIc   // the native copy: Saves\<name> to <name>.keep-*
        {
            public static int Copies; public static bool Fail, RenameFail, Missing, Split; public static int Asides; public static string From, Bytes, Note = "", Line = ""; public static Action OnCarry; public static bool MustBeNew, Taken;
            public static int KeepFrom(string n) { From = n; return 1; }
            public static int Carry(int op, uint a, uint b)
            {
                if (Missing) throw new MissingMethodException();
                if (op == 13) { if (a == 3) { MustBeNew = true; Taken = false; return 1; } return a == 4 && Taken ? 1 : 0; }   // the new name's arm and answer
                if (op == 24)   // save-lost.txt
                {
                    if (a == 0) { Line += (char)b; if (b == '\n') { Note += Line; Line = ""; } return 1; }
                    if (a == 1) return Note.Length;
                    if (a == 2) return Note[(int)b];
                    Note = ""; return 1;
                }
                string k = From.ToLower(); if (k.EndsWith(".sims3")) k = k.Substring(0, k.Length - 6);
                if (OnCarry != null) OnCarry();
                if (op == 27) return a < 3 ? "Old"[(int)a] : 0;
                if (op == 26) return 0;
                if (op == 25 && Split) return 4;
                if (op == 25)   // the rename: no second file
                {
                    if (!SepWorld.Files.ContainsKey(k)) return 2;   // as native: absent from Saves is 2, before any rename
                    if (RenameFail) return -1;
                    SepWorld.Files[k + ".keep"] = SepWorld.Files[k]; SepWorld.Files.Remove(k); Asides++; return 1;
                }
                if (Fail) return -1;
                if (!SepWorld.Files.ContainsKey(k)) return 2;
                Bytes = SepWorld.Files[k]; Copies++; return 1;
            }
        }
        static int sQueued;
        static void SaveFreeze(string w) { if (!sSaveBarrier) sSbWhy = w; sSaveBarrier = true; }
        static void SaveThaw() { sSaveBarrier = false; }
        static void SgBegin() { }
        static bool SbPass(bool t, List<ulong> paged) { if (sThrow) throw new InvalidOperationException(); if (sOut.Count == 0) paged.Add(5); return false; }
        static List<ulong> SgOutChecked() { return sOut; }
        static bool SgKeepsOld() { return sOut.Count > 0; }
        static string SgLotNames(List<ulong> l) { return l.Count > 0 ? "Lot" + l[0] : ""; }
        static ulong sSgRedone, sSgMoveRedo;
        static void SgNotice(string t) { sNotice += t; }
        static void ShortcutLog(string s) { }
        static string sDiag; static int sSlept; static Action sOnSlept;
        static void DiagLine(string s) { sDiag += s + "\n"; }
        static void SaveSleep(uint t) { sSlept++; if (sOnSlept != null) sOnSlept(); System.Threading.Thread.Sleep(1); if (sSlept > 3000) throw new InvalidOperationException("the wait has no end"); }
        static void RetryWaits()
        {
            Action<object> modal = delegate(object o) { Sims3.UI.UIManager.Modal = o; };
            Action begin = delegate { New("lot"); sSlept = 0; sDiag = ""; sNotice = null; SepWorld.InSync = delegate { modal(new object()); }; };
            begin(); sOnSlept = delegate { if (sSlept == 5) modal(null); };
            Ok(SepWorld.Save(true) && Kept && sSlept == 5 && SepWorld.Files.ContainsKey("old - separate") && sDiag.Contains("separatesave: written under a new name"), "retry: waits for the open dialog, then writes, and native's log has the result");
            begin(); sOnSlept = null; sSgRetryMs = 60;
            bool saved = true; try { saved = SepWorld.Save(true); } catch (InvalidOperationException) { }
            Ok(!saved && Kept && sSlept > 0 && sSlept <= 61 && sNotice.Contains(CloudedSaveGuardCore.kSepFailed) && sDiag.Contains("separatesave: ERROR not written"), "retry: the wait ends at its limit, told and logged");
            sSgRetryMs = 10000; modal(null);
            begin(); ulong t = Simulator.CurrentTask.Value; sOnSlept = delegate { sSbGone.Add(t); modal(null); };
            Ok(!SepWorld.Save(true) && Kept && SepWorld.Files.Count == 2 && sDiag.Contains("given up in the wait"), "retry: an owner given up on in the wait writes nothing");
            sSbGone.Remove(t); modal(null);
            begin(); sOnSlept = delegate { sSaveBarrier = true; modal(null); throw new ResetException(); };
            bool up = false; try { SepWorld.Save(true); } catch (ResetException) { up = true; }
            Ok(up && !sSaveBarrier && Kept, "retry: a world quit in the wait still ends the freeze");
            sOnSlept = null; modal(null); SepWorld.InSync = null; New("");
        }
        static void ScAfterSave(List<ulong> l, bool t, uint rc, int n) { sReclouded += l.Count; }
        static bool Patch(Type t, string n, Type[] a, Type h, string x, string y) { return true; }
        static bool CnThere(string n) { return SepWorld.There(n); }
        static bool CnAny(Predicate<string> m) { foreach (string f in SepWorld.Files.Keys) if (m(f)) return true; return false; }
        public static uint Write(string name)
        {
            uint r = SbHead(name);
            if (r != 0) return r;
            if (sKind == CloudedSaveGuardCore.kMove) SaveRun.Cur.MoveBegin(Simulator.CurrentTask.Value);   // as SbRun; the hook has to clear it
            if (SepWorld.SimTold) SaveRun.Cur.sSgSimOut = "Ann";   // as SbNewName
            if (SepWorld.Found) SaveRun.Cur.sSgWarned = true;   // as SbRun's "saved anyway" warning
            if (SepWorld.AnyWay) return NewNameWrite(delegate
            {
                SepWorld.Writes.Add(CloudedSaveGuardCore.Bare(name));
                bool must = CloudedIc.MustBeNew; CloudedIc.MustBeNew = false;
                string key = CloudedSaveGuardCore.Bare(name).ToLower();
                if (SepWorld.Race > 0 && !SepWorld.There(name)) { SepWorld.Race--; if (SepWorld.Unlisted) SepWorld.Folders.Add(key); else SepWorld.Files[key] = "other"; }
                if (must && (SepWorld.There(name) || SepWorld.Folders.Contains(key))) { CloudedIc.Taken = true; return 11; }   // native SaveInfoHook
                if (SepWorld.Disk) return 5;
                if (SepWorld.Full && !SepWorld.There(name)) return 5;   // EA's own error: no name to retry
                if (SepWorld.Locked && SepWorld.There(name)) { SgNotWritten(); if (SepWorld.AfterRefuse != null) SepWorld.AfterRefuse(); return 11; }
                return 0;
            });
            return sBusy || sOut.Count > 0 && CnThere(name) ? 11u : 0u;
        }
        static void Ok(bool ok, string n) { sN++; if (!ok) { sFails++; Console.WriteLine("FAIL sepsave: " + n); } }
        static OptionsModel M { get { return Sims3.UI.Responder.Instance.OptionsModel; } }
        static void ReplaceKeepsOld()
        {
            ulong t0 = Simulator.CurrentTask.Value;
            Func<bool> saveAs = delegate { bool ok = SepWorld.Save(true); SepWorld.WriteFails = CloudedIc.RenameFail = false; return ok; };
            New(""); CloudedIc.Copies = 0; Ok(saveAs() && SepWorld.Files["old.keep"] == "old" && SepWorld.Files["old"] == "new" && CloudedIc.Copies == 0 && sNotice == null, "replace: the old save is renamed, not deleted");
            string atWrite = null; New(""); SepWorld.InSync = delegate { }; SepWorld.AfterWrite = delegate { atWrite = CloudedIc.Note; };
            Ok(saveAs() && atWrite == "*Old\n" && CloudedIc.Note == "", "replace: the note is there until the write has succeeded"); SepWorld.AfterWrite = null;
            New(""); CloudedIc.Note = "Town\n"; Ok(saveAs() && CloudedIc.Note == "Town\n*Old\n/Old\n", "replace: an earlier lost save keeps its note");
            New(""); SepWorld.WriteFails = true; saveAs(); Ok(CloudedIc.Note == "*Old\n", "replace, not written: the note stays");
            SgReplaced(1, false, "Old.sims3"); Ok(CloudedIc.Note == "*Old\n", "failed plain save: the note stays");
            SgReplaced(0, false, "old.sims3"); Ok(CloudedIc.Note == "", "failed then written plain save: no note");
            CloudedIc.Note = "*Other\n"; for (int i = 0; i < 100; i++) { CloudedIc.Note += "*Old\n"; SbNoteUnmark("Old"); Ok(CloudedIc.Note.Length < 600, "note file stays small"); }
            Ok(string.Join(",", SbNoteLive(CloudedIc.Note).ToArray()) == "*Other", "only the other name is told");
            CloudedIc.Note = "*Old\n" + new string('x', 1019) + "\n"; SbNoteUnmark("Old"); Ok(!CloudedIc.Note.Contains("Old") && CloudedIc.Note.Length <= 1024, "a longer note file: the mark is gone from what the native shows");
            CloudedIc.Note = "*Old\n" + new string('x', 1019) + "\n"; SbNoteUnmark("Old"); Ok(CloudedIc.Note == new string('x', 1019) + "\n", "a long note file: rewritten, no cancel line added past what the native shows");
            CloudedIc.Note = "*Old\n" + new string('x', 1019) + "\nLater\n"; SbNoteUnmark("Old"); Ok(CloudedIc.Note == new string('x', 1019) + "\nLater\n", "a note past 1024 characters is kept");
            CloudedIc.Note = "*Other\n*Old\n"; SbNoteUnmark("Old"); Ok(CloudedIc.Note == "*Other\n*Old\n/Old\n", "a written save keeps an earlier note");
            New(""); SepWorld.WriteFails = true; Ok(!saveAs() && SepWorld.Files["old.keep"] == "old" && sNotice.Contains("Old.sims3.keep-"), "replace, write fails: the notice says where the old save is");
            New(""); CloudedIc.RenameFail = true; CloudedIc.Fail = false; CloudedIc.Copies = 0; Ok(saveAs() && CloudedIc.Copies == 1 && CloudedIc.Bytes == "old" && sNotice == null, "replace, rename fails: a full copy");
            New(""); CloudedIc.RenameFail = true; Ok(saveAs() && SepWorld.Files["old"] == "old" && SepWorld.Files["old - separate"] == "new" && sNotice.Contains("Old - separate"), "replace, no copy either: no delete, written under a new name");
            New(""); CloudedIc.RenameFail = true; SepWorld.Live(); CloudedIc.RenameFail = false; Ok(SepWorld.Files["old"] == "old" && SepWorld.Files["old - separate"] == "new" && sNotice.Contains("Old - separate"), "new town, no copy: the same");
            // urn gap: the urn note is lost and its copy failed (disk full), the save went to a new name, that one is loaded and saved over the old name
            Action gap = delegate { New(""); SepWorld.Files["old"] = "old with grave"; SepWorld.Files["old - separate"] = "no grave"; Sims3.Gameplay.GameStates.LoadFileName = "Old - separate"; M.SaveName = "Old - separate.sims3"; CloudedIc.Note = ""; };
            gap(); Ok(saveAs() && SepWorld.Files["old.keep"] == "old with grave" && SepWorld.Files["old"] == "new" && sNotice == null, "urn gap: the old file stays as .keep-");
            gap(); CloudedIc.RenameFail = true; Ok(saveAs() && SepWorld.Files["old"] == "old with grave" && sNotice != null, "urn gap, neither rename nor copy: the old file is not written over");
            Sims3.Gameplay.GameStates.LoadFileName = null;
            New(""); CloudedIc.Missing = true; Ok(saveAs() && SepWorld.Files["old"] == "old" && SepWorld.Files["old - separate"] == "new", "older asi: the save goes through, the old one stays");
            CloudedIc.Missing = false;
            New(""); Simulator.CurrentTask.Value = 41; SbClaim(); SbDrop(); sLive = false; Ok(SgBeforeDelete("Old") && sNotice == kSbLaterLost, "a dropped Save As with CbLive false: no delete, told");
            sLive = true; SbRelease(true); Simulator.CurrentTask.Value = t0;
            New(""); ulong t = Simulator.CurrentTask.Value; SaveRun.SepBegin(t); SgBeforeDelete("Old"); DeleteHook.Hook("Old");
            Simulator.CurrentTask.Value++; SgReplacedDone(false); SgReplacedDone(true); Ok(sNotice == null, "another task's save neither takes nor clears the notice");
            Simulator.CurrentTask.Value = t; SgReplacedDone(false); Ok(sNotice != null && sNotice.Contains("keep-"), "the owner's result is told"); SaveRun.SepTake(t);
            New(""); SgBeforeDelete("Old"); DeleteHook.Hook("Old"); SgReplaced(0, false, "Other.sims3"); SgReplacedDone(true, ""); Ok(CloudedIc.Note == "*Old\n" && sNotice == null, "a task 0 mark survives another save's finish");
            SgReplaced(0, true, "Old.sims3"); Ok(CloudedIc.Note == "*Old\n" && sNotice == null, "a travel save of the name takes neither mark nor note");
            SgReplaced(1, false, "Old.sims3"); Ok(sNotice != null && sNotice.Contains("keep-"), "a task 0 mark: its own failed write is told");
            New(""); SepWorld.Upload = false; new PassportEndHook().EndHook(); Ok(sNotice != null && sNotice.Contains("keep-"), "passport replaced, no upload: told where the old save is");
            New(""); SgBeforeDelete("Old"); DeleteHook.Hook("Old"); SbSweep(0); SbSweep(120000); Ok(sNotice != null && sNotice.Contains("keep-"), "replaced and never written: the sweep tells");
            New(""); SgBeforeDelete("Old"); Simulator.CurrentTask.Value++; DeleteHook.Hook("Old"); Ok(!SepWorld.Files.ContainsKey("old.keep") && !SepWorld.Files.ContainsKey("old"), "the menu's delete stays a delete");
            New(""); SepWorld.No = true; SepWorld.Save(true); SepWorld.No = false; DeleteHook.Hook("Old"); Ok(!SepWorld.Files.ContainsKey("old.keep") && !SepWorld.Files.ContainsKey("old"), "after No at replace?, a later delete stays a delete");
            New(""); SgBeforeDelete("Old"); DeleteHook.Hook("Mine"); Ok(!SepWorld.Files.ContainsKey("mine.keep") && !SepWorld.Files.ContainsKey("mine"), "another name is deleted");
            New(""); t = Simulator.CurrentTask.Value; SaveRun.SepBegin(t); SgBeforeDelete("Old"); DeleteHook.Hook("Old");
            Ok(SgReplaced(11, false, "Old") == 11 && sNotice == null, "under SaveHook the inner result is not told"); SaveRun.SepTake(t); SgReplacedDone(true);
            New(""); SgBeforeDelete("Old"); DeleteHook.Hook("Old"); Ok(SgReplaced(11, false, "Old") == 11 && sNotice.Contains("keep-"), "a later task's refused write says it too");
        }
        static void New(string why)
        {
            CloudedIc.Note = ""; SgSepReset(); SaveRun.MoveReset(); CloudedIc.Fail = true; sSgOutKept.Clear(); sSgCopyTold.Clear(); sOut.Clear(); sBusy = sThrow = sSaveBarrier = false; sReclouded = 0; sNotice = null; sSbWhy = null;
            SepWorld.Asked = 0; SepWorld.Files.Clear(); SepWorld.Files["old"] = "old"; SepWorld.Files["mine"] = "old"; SepWorld.Typed = "Old"; SepWorld.Upload = true; SepWorld.PreThrow = false; SepWorld.AnyWay = true; M.SaveName = "";
            SepWorld.AfterAsk = delegate { sBusy = sThrow = false; sOut.Clear(); };   // the reason is gone at the write: the lot loads on retry
            if (why == "lot" || why == "lot stays") sOut.Add(9);
            if (why == "lot stays") { SepWorld.AfterAsk = null; SepWorld.AnyWay = false; }
            if (why == "busy") sBusy = true;
            if (why == "throw") sThrow = true;
        }
        static void CopyFirst()
        {
            // the lot stays out; the write refusals of step 4 are not modelled here (AnyWay)
            Action<string> load = delegate(string why) { New(""); sOut.Add(9); sQueued = 0; CloudedIc.Copies = 0; CloudedIc.Fail = false; CloudedIc.Bytes = null; Sims3.Gameplay.GameStates.LoadFileName = "Old.sims3"; M.SaveName = "Old.sims3"; };
            load("");
            Ok(SepWorld.Save(false) && CloudedIc.Copies == 1 && CloudedIc.Bytes == "old" && sNotice.Contains("Lot9"), "copy first: copy holds the old save, then it is written");
            sNotice = null; Ok(SepWorld.Save(false) && CloudedIc.Copies == 1 && sNotice == null, "copy first: one copy and one notice per lot");
            sSgShort.Add(new SgEntry { Id = 8, Whole = true }); sOut.Clear(); sNotice = null; Ok(SepWorld.Save(false) && sNotice != null && sNotice.Contains("restored from an older saved version: Lot8") && !sNotice.Contains("could not be loaded"), "whole repair at the save: told as restored, got " + sNotice); sSgShort.Clear(); sOut.Add(9);
            load(""); CloudedIc.Fail = true;
            Ok(SepWorld.Save(false) && Kept && SepWorld.Files["old - separate"] == "new" && M.SaveName == "Old - separate.sims3" && sNotice.Contains("Old - separate"), "copy fails: written under a new name, old save untouched, name told");
            sNotice = null; Ok(SepWorld.Save(false) && Kept && SepWorld.Files.Count == 3 && sNotice != null && sNotice.Contains("Old - separate"), "copy fails: the autosave writes the same new file, and says where");
            sOut.Add(8); sNotice = null; Ok(SepWorld.Save(false) && Kept && SepWorld.Files.Count == 4 && SepWorld.Files["old - separate 2"] == "new" && sNotice.Contains("Old - separate 2"), "copy fails, another lot missing now: our own file is kept, a next name is told");
            sNotice = null; SgCopyTell(new List<ulong>(), sSgOurs, sSgOurs, true, new SaveRun()); Ok(sNotice == CloudedSaveGuardCore.kKeepFailed, "copy of the file being written fails, same name: said");
            SaveRun told = new SaveRun(); told.sSgSaid.Add(CloudedSaveGuardCore.kKeepFailed); sNotice = null; SgCopyTell(new List<ulong>(), "Old - separate", "Old - separate", true, told);
            Ok(sNotice == null, "the write already said the copy failed: not twice");
            SaveRun.Cur = new SaveRun(); sNotice = null; SgSay("a"); SgSay("a"); Ok(sNotice == "aa", "two saves outside a retry: both told"); SaveRun.Cur = new SaveRun();
            SgSay("a"); SaveRun.Cur.sSgNewName = true; sNotice = null; SgSay("a"); SgSay("b"); Ok(sNotice == "b", "the retry of one save: only what was not said"); SaveRun.Cur = new SaveRun(); SgSay("a"); SaveRun.Cur = new SaveRun(); SaveRun.Cur.sSgNewName = true; sNotice = null; SgSay("a"); Ok(sNotice == "a", "the next save under a new name says it again"); SaveRun.Cur = new SaveRun();
            load(""); CloudedIc.Fail = true; SepWorld.AfterWrite = delegate { sOut.Clear(); };   // the write brings the lot back: the new file holds it
            bool first = SepWorld.Save(false); SepWorld.AfterWrite = null; sOut.Clear(); sOut.Add(9);
            Ok(first && SepWorld.Save(false) && SepWorld.Files.ContainsKey("old - separate 2"), "lot written good, then out again: our own file is kept");
            load(""); CloudedIc.Fail = true; SepWorld.Files["old - separate"] = "other";
            Ok(SepWorld.Save(false) && SepWorld.Files["old - separate"] == "other" && SepWorld.Files["old - separate 2"] == "new", "copy fails, name taken: the next free name");
            load(""); Sims3.Gameplay.GameStates.LoadFileName = null; M.SaveName = ""; SepWorld.Typed = "Brand";
            Ok(SepWorld.Save(false) && CloudedIc.Copies == 0 && Kept && SepWorld.Files.ContainsKey("brand"), "never saved: nothing to copy, EA's name dialog");
            // the name dialog cancelled is no failure; EA refusing before it opens is one
            Simulator.CurrentTask.Value = 7;
            load(""); SepWorld.Typed = null; sSbCancelledBy = 0;
            Ok(!SepWorld.Save(true) && sSbCancelledBy == Simulator.CurrentTask.Value && sSbCancelledBy != 0, "cancelled name dialog: a cancel");
            // a town never saved has no loaded file but can have a name: no dialog, so a failed write is a failure
            load(""); Sims3.Gameplay.GameStates.LoadFileName = null; SepWorld.WriteFails = true; sSbCancelledBy = 0;
            Ok(!SepWorld.Save(false) && sSbCancelledBy == 0, "no dialog, write fails, no loaded file: not a cancel");
            load(""); SepWorld.Typed = "Old"; sSbCancelledBy = 0;
            Ok(!SepWorld.Save(true) && sSbCancelledBy == 0, "Save As under the same name, write fails: not a cancel");
            SepWorld.WriteFails = false;
            for (int r = 0; r < 4; r++)
            {
                load(""); SepWorld.Typed = "Brand"; sSbCancelledBy = 0;
                Sims3.Gameplay.Gameflow.Disabled = r == 0; Sims3.UI.UIManager.Modal = r == 1 ? new object() : null; Sims3.UI.ScreenGrabController.InProgress = r == 2; M.UiOff = r == 3;
                Ok(!SepWorld.Save(true) && sSbCancelledBy == 0, "EA refuses before the dialog, not a cancel: " + r);
                Sims3.Gameplay.Gameflow.Disabled = false; Sims3.UI.UIManager.Modal = null; Sims3.UI.ScreenGrabController.InProgress = false; M.UiOff = false;
            }
            load(""); CloudedIc.Fail = true; Sims3.Gameplay.Gameflow.Disabled = true; sNotice = null;   // nothing written after a failed copy
            Ok(!SepWorld.Save(false) && sNotice == CloudedSaveGuardCore.kSepFailed && Kept, "copy and write both fail: told");
            Sims3.Gameplay.Gameflow.Disabled = false;
            load(""); Sims3.Gameplay.Gameflow.Disabled = true; sNotice = null;
            Ok(!SepWorld.Save(false) && sNotice == null, "a refusal after a good copy stays EA's");
            Sims3.Gameplay.Gameflow.Disabled = false;
            load(""); sBusy = sQueueEnds = true;
            Ok(SepWorld.Save(false) && sQueued == 1, "second save during a save: queued, then written");
            // after a trip home or Edit Town of another world EA's name is "<name>.sims3:<world>" (GameStates.SetLoadFileName)
            load(""); Sims3.Gameplay.GameStates.LoadFileName = "Old.sims3:Sunset Valley";
            Ok(SepWorld.Save(false) && CloudedIc.Copies == 1 && CloudedIc.From == "Old.sims3" && CloudedIc.Bytes == "old", "world suffix: the file is copied");
            load(""); Sims3.Gameplay.GameStates.LoadFileName = "Old.sims3:Sunset Valley"; CloudedIc.Fail = true;
            Ok(SepWorld.Save(false) && Kept && SepWorld.Files.ContainsKey("old - separate") && M.SaveName == "Old - separate.sims3" && !sNotice.Contains(":Sunset"), "world suffix, copy fails: a new name, the old file untouched");
            Ok(SepWorld.Save(false) && SepWorld.Files.Count == 3, "world suffix: the same new file again");
            Ok(new List<string>(SepWorld.Files.Keys).TrueForAll(k => k.IndexOf(':') < 0), "world suffix: no file name holds ':'");
            // no listed save of that name: still no ':' in what is written
            load(""); SepWorld.Files.Remove("old"); Sims3.Gameplay.GameStates.LoadFileName = "Old.sims3:Sunset Valley"; CloudedIc.Fail = true;
            Ok(SepWorld.Save(false) && M.SaveName.IndexOf(':') < 0 && new List<string>(SepWorld.Files.Keys).TrueForAll(k => k.IndexOf(':') < 0), "world suffix, no listed file: no ':' in the name");
            Sims3.Gameplay.GameStates.LoadFileName = null; sOut.Clear();
        }

        // Save As over a name EA was kept from deleting, and no new name can be written either
        static void NewNameFails()
        {
            bool copied = false;
            Action<bool, bool> run = delegate(bool copyFails, bool aside)
            {
                New("lot"); M.SaveName = "mine.sims3"; SepWorld.NewFails = true; CloudedIc.Fail = true; SepWorld.InSync = delegate { CloudedIc.Fail = copyFails; };   // the first copy failed, or EA would have replaced it
                CloudedIc.RenameFail = !aside; CloudedIc.Copies = CloudedIc.Asides = 0; copied = false;
                SepWorld.AfterWrite = delegate { copied = SaveRun.Cur.sSgCopied; };
            };
            run(true, true); CloudedIc.Split = true; sNotice = ""; SepWorld.Save(true);
            Ok(CloudedIc.Asides == 0 && sNotice.Contains("split over two folders") && !sNotice.Contains("was not changed"), "split old save: told as split, never as unchanged, got " + sNotice);
            Ok(!CloudedSaveGuardCore.kSepFailed.Contains("not changed") && !CloudedSaveGuardCore.CopyNewNameNotice("", "x").Contains("not changed") && !CloudedSaveGuardCore.Unchanged(kSgNotSaved).Contains("not changed"), "after a split no notice says unchanged");
            run(true, true); CloudedIc.Split = true; sCanList = true; sListed = 0; sNotice = ""; bool wrote = SepWorld.Save(true);
            Ok(!wrote && SepWorld.Files["old"] == "old" && sListed > 0 && sNotice.Contains("split over two folders"), "split old save, a new name can follow: not written over, listed, got " + sNotice);
            sCanList = false;
            CloudedIc.Split = false; CloudedSaveGuardCore.OldSplit = false; Ok(CloudedSaveGuardCore.kSepFailed.Contains("not changed") && CloudedSaveGuardCore.Unchanged(kSgNotSaved) == kSgNotSaved, "no split: the wording stands");
            SepWorld.NewFails = false; SepWorld.InSync = null; SepWorld.AfterWrite = null; New("throw"); sSgOursFrom = "Old"; sSgOurs = "Old - separate"; sSgOursLots = new List<ulong>(); SepWorld.Files["old - separate"] = "ours"; M.SaveName = "Old.sims3";
            SepWorld.Save(false); Ok(SepWorld.Files["old - separate"] == "ours" && M.SaveName == "Old - separate 2.sims3", "copy first throws: our own separate save is not written over, got " + M.SaveName);
            run(false, false); sSgOursFrom = "Old"; sSgOurs = "Old - separate"; sSgOursLots = null;
            Ok(SepWorld.Save(true) && SepWorld.Files["old"] == "new" && M.SaveName == "Old.sims3", "new name fails: written over the old save");
            Ok(CloudedIc.Copies == 1 && CloudedIc.Bytes == "old" && CloudedIc.Asides == 0 && copied, "new name fails: one copy, made before the write");
            Ok(sNotice.Contains("saved as \"Old\"") && sNotice.Contains("Old.sims3.keep-") && !sNotice.Contains(CloudedSaveGuardCore.kSepFailed), "new name fails: told, got " + sNotice);
            Ok(sSgOursFrom == null && !sSaveBarrier && sSgPrePaged.Count == 0, "new name fails: no redirect and no freeze left");
            run(false, false); sSgReplacedOld = "Old"; sSgReplacedTask = Simulator.CurrentTask.Value; sNotice = null;
            Ok(SepWorld.Save(true) && !sNotice.Contains("The new save was not written") && sSgReplacedOld == null, "replace, written over after all: not told as unwritten, got " + sNotice);
            run(true, false); sSgReplacedOld = "Old"; sSgReplacedTask = Simulator.CurrentTask.Value; sNotice = null;
            Ok(!SepWorld.Save(true) && sNotice.Contains("The new save was not written") && sSgReplacedOld == null, "replace, nothing written: told, got " + sNotice);
            run(true, true);
            Ok(SepWorld.Save(true) && SepWorld.Files["old"] == "new" && SepWorld.Files["old.keep"] == "old" && CloudedIc.Asides == 1 && sNotice.Contains("renamed"), "new name and copy fail: the old save is set aside, then written");
            run(true, true); SepWorld.WriteFails = true; sNotice = null;
            Ok(!SepWorld.Save(true) && SepWorld.Files["old.keep"] == "old" && CloudedIc.Asides == 1 && sNotice.Contains("Old.sims3.keep-"), "set aside and no write: the old save stands under .keep, told, got " + sNotice);
            SepWorld.WriteFails = false;
            run(true, false);
            Ok(!SepWorld.Save(true) && Kept && sNotice.Contains(CloudedSaveGuardCore.kSepFailed) && M.SaveName == "mine.sims3", "no new name, no copy, no setting aside: not written over");
            run(true, false); SepWorld.SimTold = true; sNotice = null; bool saved = SepWorld.Save(true); SepWorld.SimTold = false;
            Ok(!saved && Kept && sNotice.Contains("Ann could not be put back in the world. Nobody was removed.") && sNotice.Contains(CloudedSaveGuardCore.kSepFailed), "nowhere to go with a Sim not put back: both told, got " + sNotice);
            run(false, false); SepWorld.SimTold = true; sNotice = null; saved = SepWorld.Save(true); SepWorld.SimTold = false;
            Ok(saved && sNotice.Contains("Ann could not be put back in the world. Nobody was removed."), "written over with a Sim not put back: told, got " + sNotice);
            run(false, false); SepWorld.SimTold = SepWorld.Found = true; sNotice = null; saved = SepWorld.Save(true); SepWorld.SimTold = SepWorld.Found = false;
            Ok(saved && !sNotice.Contains("Nobody was removed"), "written over after the warning: no second Sim text, got " + sNotice);
            run(true, false);
            sCanList = true; sListed = 0;
            Ok(!SepWorld.Save(true) && Kept && sListed == 1 && !sNotice.Contains(CloudedSaveGuardCore.kSepFailed) && M.SaveName == "mine.sims3", "no new name, no copy, no setting aside: listed for a new name, no failure beside it");
            sCanList = false;
            run(false, false); SepWorld.InSync = delegate { CloudedIc.Fail = false; SepWorld.InSync = delegate { SepWorld.WriteFails = true; }; }; sCanList = true; sListed = 0; sListTell = null; sNotice = null;
            Ok(!SepWorld.Save(true) && sListed == 1 && sNotice == CloudedSaveGuardCore.SepKeptNotice("Old", "Lot9") && sListTell != null && sListTell.Contains("new name as soon") && sListTell.Contains(".keep-"), "the write over fails: owed under a new name, the failure told once, by the queue, got " + sNotice);
            ulong was = Simulator.CurrentTask.Value; Simulator.CurrentTask.Value = sSbTask.Value = 5;
            SepWorld.WriteFails = false; run(false, false); SepWorld.InSync = delegate { CloudedIc.Fail = false; SepWorld.InSync = delegate { SepWorld.WriteFails = true; }; }; sCanList = true; sNotice = null;
            sListed = 0; Ok(!SepWorld.Save(true) && sNotice != null && sNotice.Contains("Old") && sNotice.Contains(".keep-") && sListed == 0, "the worker's write over fails: told, got " + sNotice);
            Simulator.CurrentTask.Value = was; sSbTask.Value = 0;
            sCanList = false; SepWorld.WriteFails = false;
            run(false, false); SepWorld.InSync = delegate { CloudedIc.Fail = false; SepWorld.InSync = delegate { SepWorld.WriteFails = true; }; };
            Ok(!SepWorld.Save(true) && Kept && CloudedIc.Copies == 1 && sNotice.Contains("could not be saved.") && sNotice.Contains(".keep-") && M.SaveName == "mine.sims3", "every write fails: told, with the copy");
            SepWorld.WriteFails = false; SepWorld.InSync = null;
            run(true, true); SepWorld.InSync = delegate { SepWorld.InSync = delegate { Sims3.Gameplay.Gameflow.Disabled = true; }; };
            Ok(!SepWorld.Save(true) && Kept && CloudedIc.Asides == 0, "EA refuses to save by now: the old save is not renamed");
            Sims3.Gameplay.Gameflow.Disabled = false; SepWorld.InSync = null; SepWorld.NewFails = false; CloudedIc.RenameFail = false; SepWorld.AfterWrite = null;
        }

        static void TenAutosaves()
        {
            New(""); sOut.Add(9); CloudedIc.Fail = true; SepWorld.AnyWay = true; Sims3.Gameplay.GameStates.LoadFileName = "Old"; M.SaveName = "Old.sims3";
            int files = SepWorld.Files.Count;
            bool all = true; for (int i = 0; i < 10; i++) all &= SepWorld.Save(false);
            Ok(all && SepWorld.Files.Count == files + 1 && Kept, "ten autosaves, no copy: one new file, the old one untouched");
            // reload of the new file: nothing in memory is left
            SgSepReset(); SepWorld.AfterAsk = null; sOut.Clear(); sOut.Add(9); Sims3.Gameplay.GameStates.LoadFileName = "Old - separate"; M.SaveName = "Old - separate.sims3"; SepWorld.Files["old - separate"] = "old";
            for (int i = 0; i < 10; i++) all &= SepWorld.Save(false);
            Ok(all && SepWorld.Files.Count == files + 2 && SepWorld.Files["old - separate"] == "old" && SepWorld.Files["old - separate 2"] == "new" && Kept, "reloaded new file, no copy: not written by this session, kept; one next file for ten saves");
            Sims3.Gameplay.GameStates.LoadFileName = null; sOut.Clear();
        }

        // docs/12393: the old save can be neither copied nor renamed
        static void LockedOld()
        {
            ulong task = Simulator.CurrentTask.Value;
            Action<string> load = delegate(string kind) { New(""); CloudedSaveGuardCore.Separate = true; SepWorld.AfterAsk = null; SepWorld.Locked = true; SepWorld.Full = false; CloudedIc.Fail = CloudedIc.RenameFail = false; CloudedIc.Bytes = null; SepWorld.Race = 0; SepWorld.Unlisted = false; SepWorld.Folders.Clear(); SepWorld.Writes.Clear(); sKind = kind; Sims3.Gameplay.GameStates.LoadFileName = "Old.sims3"; M.SaveName = "Old.sims3"; };   // Separate as ApplySeparateSave sets it
            Func<string> wrote = delegate { return string.Join(",", SepWorld.Writes.ToArray()); };
            Func<string, bool> other = delegate(string n) { return SepWorld.Files.ContainsKey(n) && SepWorld.Files[n] == "other"; };
            load("save");
            Ok(SepWorld.Save(false) && Kept && wrote() == "Old,Old - separate" && SepWorld.Files["old - separate"] == "new" && M.SaveName == "Old - separate.sims3", "locked old save: written under a new name, got " + wrote());
            Ok(sNotice != null && sNotice.Contains("\"Old - separate\"") && !sNotice.Contains(kSgNotSaved), "locked old save: the notice names the new save, got " + sNotice);
            SepWorld.Writes.Clear(); sNotice = null; SepWorld.Files["old - separate"] = "ours";
            Ok(SepWorld.Save(false) && wrote() == "Old - separate,Old - separate 2" && SepWorld.Files["old - separate"] == "ours" && sNotice.Contains("\"Old - separate 2\""), "our own new save locked too: the next name, got " + wrote());
            // the name is free at the check and there at the write
            load("save"); SepWorld.Race = 1;
            Ok(SepWorld.Save(false) && Kept && other("old - separate") && SepWorld.Files["old - separate 2"] == "new" && sNotice.Contains("\"Old - separate 2\""), "name taken before the write: the next one, got " + wrote());
            load("save"); CloudedIc.Fail = true; sOut.Add(9); SepWorld.Race = 1;   // the first write is under a new name already
            Ok(SepWorld.Save(false) && Kept && other("old - separate") && wrote() == "Old - separate,Old - separate 2" && SepWorld.Files["old - separate 2"] == "new", "copy first fails, its new name taken before the write: the next one, got " + wrote());
            foreach (bool first in new bool[] { false, true })
            {
                load("save"); SepWorld.Race = 2; SepWorld.Unlisted = true; if (first) { CloudedIc.Fail = true; sOut.Add(9); }
                Ok(SepWorld.Save(false) && Kept && wrote() == (first ? "" : "Old,") + "Old - separate,Old - separate 2,Old - separate 3" && SepWorld.Files["old - separate 3"] == "new", "taken by folders EA does not list: each name asked once, got " + wrote());
            }
            load("save"); SepWorld.Race = 9; CloudedIc.Copies = 0;
            Ok(!SepWorld.Save(false) && Kept && CloudedIc.Copies == 1 && CloudedIc.Bytes == "old" && SepWorld.Writes.Count == 5 && SepWorld.Writes[4] == "Old" && other("old - separate") && other("old - separate 3") && sNotice == CloudedSaveGuardCore.OverNotice("", "Old", false, true) && sNotice.Contains(".keep-") && M.SaveName == "Old.sims3", "every name taken: copied, then tried over the old save, told, got " + wrote() + " " + sNotice);
            // a town move: new name first, unsaved with the notice only if that fails
            load(CloudedSaveGuardCore.kMove);
            Ok(SepWorld.Save(false) && Kept && wrote() == "Old,Old - separate" && sNotice.Contains("\"Old - separate\"") && !SaveRun.MoveTake(Simulator.CurrentTask.Value), "town move, locked old save: saved under a new name and it goes on, got " + wrote());
            load(CloudedSaveGuardCore.kMove); SepWorld.Race = 9; CloudedIc.Copies = 0;
            Ok(!SepWorld.Save(false) && Kept && CloudedIc.Copies == 1 && CloudedIc.Bytes == "old" && SepWorld.Writes.Count == 5 && SepWorld.Writes[4] == "Old" && sNotice == CloudedSaveGuardCore.MoveFailedNotice(true, true) && !SaveRun.MoveTake(Simulator.CurrentTask.Value), "town move, no new name either: copied, tried over the old save, goes on unsaved with no move mark left, told, got " + wrote() + " " + sNotice);
            load(CloudedSaveGuardCore.kMove); SepWorld.Race = 9; CloudedIc.Copies = 0; CloudedIc.Fail = CloudedIc.RenameFail = true;
            Ok(!SepWorld.Save(false) && Kept && sNotice != null && sNotice.Contains("household may not arrive") && !sNotice.Contains(CloudedSaveGuardCore.kSepFailed) && !SaveRun.MoveTake(Simulator.CurrentTask.Value), "town move, no new name, no copy, no setting aside: told as a move, not as a plain failure, got " + wrote() + " " + sNotice);
            CloudedIc.Fail = CloudedIc.RenameFail = false;
            load(CloudedSaveGuardCore.kMove); CloudedIc.Fail = true; sOut.Add(9); SepWorld.Full = true;   // the copy fails, then the write under the new name
            Ok(!SepWorld.Save(false) && Kept && wrote() == "Old - separate" && sNotice == CloudedSaveGuardCore.MoveFailedNotice(true, false) && !SaveRun.MoveTake(Simulator.CurrentTask.Value), "town move, no copy and a full disk: goes on unsaved, told, got " + wrote() + " " + sNotice);
            load(CloudedSaveGuardCore.kMove); SepWorld.Full = true; CloudedIc.Copies = 0;   // the same with the copy skipped: the retry fails
            Ok(!SepWorld.Save(false) && Kept && CloudedIc.Copies == 1 && CloudedIc.Bytes == "old" && wrote() == "Old,Old - separate,Old" && sNotice == CloudedSaveGuardCore.MoveFailedNotice(true, true) && !SaveRun.MoveTake(Simulator.CurrentTask.Value), "town move, locked old save and a full disk: copied, tried over it, goes on unsaved, told, got " + wrote() + " " + sNotice);
            load(CloudedSaveGuardCore.kMove); CloudedIc.Fail = SepWorld.Locked = false; SepWorld.Disk = true; sOut.Add(9); CloudedIc.Copies = 0;   // the copy is made, then EA's own write fails
            Ok(!SepWorld.Save(false) && Kept && CloudedIc.Copies == 1 && wrote() == "Old" && sNotice == CloudedSaveGuardCore.MoveFailedNotice(true, true) && !SaveRun.MoveTake(Simulator.CurrentTask.Value), "town move, old save copied and a full disk: goes on unsaved, told, got " + wrote() + " " + sNotice);
            load(CloudedSaveGuardCore.kMove); SepWorld.Locked = false; SepWorld.Disk = true;   // no lot out: no copy was needed, none is promised
            Ok(!SepWorld.Save(false) && Kept && sNotice == CloudedSaveGuardCore.MoveFailedNotice(true, false) && sNotice.Contains("household may not arrive") && sNotice.Contains("load that save") && !sNotice.Contains("safety copy") && !SaveRun.MoveTake(Simulator.CurrentTask.Value), "town move, no copy and a full disk: goes on unsaved, told, got " + sNotice);
            Ok(!CloudedSaveGuardCore.MoveFailedNotice(false, false).Contains("load that save") && CloudedSaveGuardCore.MoveFailedNotice(false, true).Contains(".keep-"), "town move, no old save: nothing to load is promised; a renamed one is named");
            Ok(!CloudedSaveGuardCore.RestoredSaveNotice("Lot9", false).Contains("full copy") && CloudedSaveGuardCore.RestoredSaveNotice("Lot9", true).Contains("full copy"), "restored lots: a full copy is named only when one was made");
            load("save"); SepWorld.Locked = false; SepWorld.Disk = true;
            Ok(!SepWorld.Save(false) && Kept && string.IsNullOrEmpty(sNotice), "a normal save on a full disk: EA's own error only, got " + sNotice);
            // moved, before live mode: EA still holds the moving name, and the player can save from Edit Town
            load("save"); SepWorld.Disk = false; Sims3.Gameplay.GameStates.MovingWorldName = "x";
            Ok(SepWorld.Save(false) && Kept && wrote() == "Old,Old - separate", "the new town's Edit Town, locked old save: written under a new name, got " + wrote());
            load("save"); Sims3.Gameplay.GameStates.WorldMoveRequested = true;
            Ok(!SepWorld.Save(false) && Kept && wrote() == "Old" && sNotice == kSgNotSaved, "during the move itself: told only, got " + wrote() + " " + sNotice);
            // a trip starts after the locked old save refused the write: no new name can follow, the Sim not put back is still told
            Sims3.Gameplay.GameStates.WorldMoveRequested = false; Sims3.Gameplay.GameStates.MovingWorldName = null;
            load("save"); SepWorld.SimTold = true; SepWorld.AfterRefuse = delegate { Sims3.Gameplay.GameStates.IsTravelling = true; }; sNotice = null; bool tripSim = SepWorld.Save(false);
            SepWorld.SimTold = false; SepWorld.AfterRefuse = null; Sims3.Gameplay.GameStates.IsTravelling = false;
            Ok(!tripSim && Kept && wrote() == "Old" && sNotice != null && sNotice.Contains("Ann could not be put back in the world."), "a trip after a refused write, a Sim not put back: no new name, the Sim is told, got " + wrote() + " " + sNotice);
            Sims3.Gameplay.GameStates.WorldMoveRequested = false; Sims3.Gameplay.GameStates.MovingWorldName = null;
            // no SaveHook around the write (another mod's direct SaveGame): no retry, so told
            load("save"); SaveRun.Cur = new SaveRun(); Simulator.CurrentTask.Value = 77; SgNotWritten();
            Ok(sNotice == kSgNotSaved && !SaveRun.Cur.sSgKeepOld, "direct SaveGame that cannot be listed: told it is not saved");
            // a direct SaveGame during a town move: the world's end drops the list, so nothing is listed or written, only told
            load("save"); SaveRun.Cur = new SaveRun(); sCanList = true; sListed = 0; Sims3.Gameplay.GameStates.WorldMoveRequested = true; Sims3.Gameplay.GameStates.MovingWorldName = "x"; SgNotWritten(); sCanList = false;
            Sims3.Gameplay.GameStates.WorldMoveRequested = false; Sims3.Gameplay.GameStates.MovingWorldName = null;
            Ok(sNotice == kSgNotSaved && sListed == 0 && !SaveRun.Cur.sSgKeepOld && Kept && wrote() == "", "direct SaveGame during a town move: not saved, old save untouched, told, got " + sNotice);
            load("save"); SaveRun.Cur = new SaveRun(); sCanList = true; sListed = 0; SgNotWritten(); sCanList = false;
            Ok(sListed == 1 && string.IsNullOrEmpty(sNotice) && !SaveRun.Cur.sSgKeepOld, "direct SaveGame: listed for a new name, no 'not saved' beside it, got " + sNotice);
            Simulator.CurrentTask.Value = task;
            // a Sim not put back and the new name: one notice with both
            string one = "Ann could not be put back in the world. " + CloudedSaveGuardCore.CopyNewNameNotice("", "Old - separate") + " Nobody was removed.";
            // a kept name, a taken name, a write not written: no copy failed there, none is claimed
            Ok(!CloudedSaveGuardCore.CopyNewNameNotice("", "x").Contains("copied"), "new name notice claims no failed copy");
            load("save"); SepWorld.SimTold = true; SepWorld.Locked = true; SepWorld.AnyWay = true; sNotice = null; bool told = SepWorld.Save(false); SepWorld.SimTold = false;
            Ok(told && sNotice == one, "a Sim and the new name: one notice, got " + sNotice);
            load("save"); SepWorld.SimTold = true; sOut.Add(9); sNotice = null; told = SepWorld.Save(false); SepWorld.SimTold = false; sOut.Clear();
            Ok(told && sNotice != null && sNotice.StartsWith("Ann could not be put back") && sNotice.Contains("could not be loaded back completely") && sNotice.Contains("saved as \"Old - separate\""), "a Sim, a lot out and the new name: all told, got " + sNotice);
            load("save"); SepWorld.SimTold = SepWorld.Found = true; SepWorld.Locked = true; SepWorld.AnyWay = true; sNotice = null; told = SepWorld.Save(false); SepWorld.SimTold = SepWorld.Found = false;
            Ok(told && sNotice == CloudedSaveGuardCore.CopyNewNameNotice("", "Old - separate"), "a retry that warned: only the new name, got " + sNotice);
            load(CloudedSaveGuardCore.kMove); SepWorld.SimTold = true; sNotice = null; told = SepWorld.Save(false); SepWorld.SimTold = false;
            Ok(told && sNotice == one && !SaveRun.MoveTake(Simulator.CurrentTask.Value), "town move with a Sim not put back: one notice and it goes on, got " + sNotice);
            SepWorld.Locked = SepWorld.Full = SepWorld.Disk = false; SepWorld.Race = 0; sKind = "save"; SaveRun.Cur = new SaveRun(); Sims3.Gameplay.GameStates.LoadFileName = null; New("");
        }

        static bool Kept { get { return SepWorld.Files.ContainsKey("old") && SepWorld.Files["old"] == "old"; } }

        static int Main()
        {
            sSgUpload = typeof(Sims3.Gameplay.Passport.Passport).GetField("mUploadSim", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (string why in new string[] { "lot", "lot stays", "busy", "throw" })
                foreach (string route in new string[] { "save as", "new town", "passport" })
                foreach (string typed in new string[] { "Old", "Old.sims3", "OLD.SIMS3", "Old.sims3.sims3", "OLD.SIMS3.SIMS3" })
                {
                    if (route != "save as" && typed.Length > 9) continue;   // there a doubled extension is another file, tested below
                    string n = route + ", " + why + ", " + typed + ": ";
                    New(why); SepWorld.Typed = typed; if (route == "save as") M.SaveName = "mine.sims3";
                    if (route == "save as") SepWorld.Save(true); else if (route == "new town") SepWorld.Live(); else { new PassportEndHook().EndHook(); Ok(Kept, n + "kept after the wizard"); SepWorld.Later(); }
                    Ok(Kept, n + "the existing file is not written over");
                    Ok(string.Equals(M.SaveName, "Old - separate.sims3", StringComparison.OrdinalIgnoreCase), n + "the player is on the new name");
                    Ok(sNotice != null && sNotice.Contains("Lot9") == why.StartsWith("lot"), n + "the lot is named");
                    Ok(!sSaveBarrier && sSgPrePaged.Count == 0, n + "no freeze left");
                    // the next plain save: EA asks for a name when it has none
                    sOut.Clear(); sBusy = sThrow = false; SepWorld.AfterAsk = null; SepWorld.Typed = "Other";
                    Ok(SepWorld.Save(false) && Kept, n + "the next plain save leaves the file alone");
                    // asked again with every lot in, and the player agrees: EA's normal replace
                    SepWorld.Typed = "Old"; Ok(SepWorld.Save(true) && SepWorld.Files["old"] == "new" && SepWorld.Save(false), n + "an agreed replace works, and saves after it");
                }
            // every lot in: EA asks before it replaces, whatever extension was typed
            foreach (string route in new string[] { "save as", "new town", "passport" })
                foreach (string typed in new string[] { "Old", "Old.sims3", "OLD.SIMS3", "Old.sims3.sims3", "OLD.SIMS3.SIMS3" })
                {
                    bool other = route != "save as" && typed.Length > 9;   // EA writes the forced name as typed: Old.sims3.sims3
                    foreach (bool doubled in new bool[] { false, true })
                    {
                        New(""); SepWorld.Typed = typed; if (doubled) SepWorld.Files["old.sims3"] = "old";
                        if (route == "save as") SepWorld.Save(true); else if (route == "new town") SepWorld.Live(); else { new PassportEndHook().EndHook(); SepWorld.Later(); }
                        string n = route + ", all in, " + typed + (doubled ? ", doubled file there: " : ": ");
                        Ok(SepWorld.Asked == (other && !doubled ? 0 : 1), n + "asked only for the file that is written");
                        Ok(Kept == other && (!doubled || (SepWorld.Files["old.sims3"] == "new") == other), n + "only that file is written");
                    }
                }
            // the old town's name is still the save's name after "Continue without saving"
            New("lot"); M.SaveName = "OLD.sims3"; SepWorld.Live(); Ok(Kept && M.SaveName.ToLower() == "old - separate.sims3", "new town under the old town's name: kept, the player is on the new name");
            New("lot"); M.SaveName = "mine"; SepWorld.Live(); Ok(Kept && M.SaveName == "Old - separate.sims3", "new town: the player is on the new name");
            New("lot"); SepWorld.Live(); M.SaveName = "Old.sims3"; Ok(SepWorld.Save(false) && Kept && SepWorld.Files.Count == 3, "a kept name set again goes to the same new file");
            New("lot"); SepWorld.Live(); Ok(SbHead("") == 11 && SbHead(null) == 0, "an unreadable name is refused, a travel save is not touched");
            New("lot"); M.SaveName = "mine.sims3"; SepWorld.PreThrow = true; try { SepWorld.Save(true); } catch (InvalidOperationException) { } Ok(Kept && M.SaveName == "mine.sims3", "a save that throws puts the name back");
            New("lot"); SepWorld.PreThrow = true; try { SepWorld.Live(); } catch (InvalidOperationException) { } Ok(Kept && M.SaveName == "", "a new-town save that throws puts the name back");
            // a town move whose save is refused at the head of SbRun: MoveHook must find the refusal by the task
            New("lot"); SepWorld.Live(); Ok(SbHead("Old", CloudedSaveGuardCore.kMove) == 11 && SaveRun.MoveTake(Simulator.CurrentTask.Value), "town move: a kept name stops the move");
            New(""); SaveRun.SepBegin(Simulator.CurrentTask.Value); SaveRun.SepKeepOld(Simulator.CurrentTask.Value);
            Ok(SbHead("Old", CloudedSaveGuardCore.kMove) == 11 && SaveRun.MoveTake(Simulator.CurrentTask.Value), "town move: a kept file stops the move");
            New("lot"); SepWorld.Live(); Ok(SbHead("Old") == 11 && !SaveRun.MoveTake(Simulator.CurrentTask.Value), "a refused plain save leaves no move mark");
            New("lot"); SepWorld.Files["old - separate"] = "old"; SepWorld.Live(); Ok(Kept && SepWorld.Files["old - separate"] == "old" && M.SaveName == "Old - separate 2.sims3", "the new name is taken: the next free one");
            // the player agreed, but EA's delete left the file: the kept mark goes with the agreement, not with the file
            foreach (string typed in new string[] { "Old", "Old.sims3" })
            {
                New("lot"); SepWorld.Live(); SepWorld.DeleteFails = true; SepWorld.Typed = typed;
                Ok(SepWorld.Save(true) && SepWorld.Files["old"] == "new", typed + ": an agreed replace works when the delete left the file");
                New("lot"); SepWorld.Live(); SepWorld.Typed = typed; SepWorld.Live(); Ok(SepWorld.Files["old"] == "new", typed + ": the same on the new-town route");
                SepWorld.DeleteFails = false;
            }
            // the rename refused and a full copy made instead: EA's own delete runs and leaves the file; the agreed name is written over
            New("lot"); SepWorld.Live(); CloudedIc.Fail = false; CloudedIc.RenameFail = true; SepWorld.DeleteFails = true;
            Ok(SepWorld.Save(true) && SepWorld.Files["old"] == "new" && CloudedIc.Copies == 1, "an agreed replace after a refused rename works when the delete left the file");
            CloudedIc.RenameFail = SepWorld.DeleteFails = false;
            New("lot"); SepWorld.Live(); Ok(new LiveExistsHook().ExistsHook("Old") && SbHead("Old") == 11, "asked but not agreed: the name stays kept");
            DeleteHook.Hook("Other"); Ok(SbHead("Old") == 11, "another file's delete does not free the name");
            foreach (string why in new string[] { "lot", "throw", "busy" }) { New(why); Ok(SgBeforeDelete("Old"), why + ": the file is kept"); sBusy = false; Ok(!sSaveBarrier, why + ": no freeze after a kept file"); }
            // SgBeforeDelete, all lots in: the freeze holds until the save, then the lots are clouded again
            New(""); Ok(!SgBeforeDelete("Old") && sSaveBarrier && sSgPrePaged.Count == 1 && sNotice == null, "all in: EA may delete, the freeze holds");
            int np; New(""); sSgNoPageIn = true; SgCopyFirst("Repro-x.sims3", out np); Ok(np == 0 && sSgPrePaged.Count == 0 && !sSaveBarrier, "a sample save: nothing is paged in before it");
            SgCopyFirst("Old", out np); Ok(sSgPrePaged.Count == 1, "an armed sample under a player's name: the lots come in as always"); sSgNoPageIn = false; SgPreEnd(false);
            SgPreEnd(true); Ok(!sSaveBarrier && sReclouded == 1, "all in: ended after the save");
            New(""); new PassportEndHook().EndHook(); Ok(sSaveBarrier && sReclouded == 0, "passport: the freeze holds while the upload runs");
            PassportErrorHook.ErrorHook(1); Ok(!sSaveBarrier && sReclouded == 1, "passport: a failed upload ends it");
            New(""); SepWorld.Upload = false; new PassportEndHook().EndHook(); Ok(!sSaveBarrier && sReclouded == 1, "passport: an upload that did not start ends it");
            New(""); SgBeforeDelete("Old"); PassportErrorHook.ErrorHook(1); Ok(sSaveBarrier, "passport: another route's freeze is not ended");
            New(""); SepWorld.Upload = true; new PassportEndHook().EndHook(); SbSweep(0); SbSweep(120000); Ok(sSaveBarrier && sReclouded == 0, "sweep: a slow upload keeps the freeze");
            Sims3.Gameplay.Passport.Passport.Set(null); SbSweep(121000); SbSweep(150000); Ok(sSaveBarrier, "sweep: the save after the upload has its own minute");
            SbSweep(182000); Ok(!sSaveBarrier && sReclouded == 1, "sweep: no save came");
            New(""); SepWorld.Upload = true; new PassportEndHook().EndHook(); SbSweep(0); SbSweep(600001); Ok(!sSaveBarrier && sReclouded == 1, "sweep: an upload that never ends has a ceiling");
            New(""); SepWorld.Upload = true; new PassportEndHook().EndHook(); PassportErrorHook.ErrorHook(1); SgBeforeDelete("Old"); SbSweep(0); SbSweep(60001); Ok(!sSaveBarrier, "sweep: after a failed upload, EA's field still set, a dead freeze thaws in a minute");
            New(""); SepWorld.Upload = true; new PassportEndHook().EndHook(); SbSweep(0); SbSweep(120000); Ok(sSaveBarrier, "sweep: an upload after a failed one counts again");
            New("lot"); SepWorld.Live(); sSgPrePaged.Add(5); SgSepReset(); Ok(sSgPrePaged.Count == 0 && SbHead("Old") == 0, "world quit clears the lots and the kept names");
            ReplaceKeepsOld();
            // the kept name remembers the player's SaveName, not the temporary one another task has in it
            New("lot"); M.SaveName = "mine.sims3"; Simulator.CurrentTask.Value = 5; bool theirs = SbClaim(); SbSet(M, "temp.sims3"); Simulator.CurrentTask.Value = 6;
            Ok(theirs && SgKeepName("Old") && SepKept.Restore("Old") == "mine.sims3", "kept under an owned SaveName: the player's own is remembered, got " + SepKept.Restore("Old")); SbRestore();
            // the ceiling dropped a nested owner's claim and a newer save owns SaveName: the late one changes nothing
            Action mover = delegate { ulong me = Simulator.CurrentTask.Value; SbDrop(); Simulator.CurrentTask.Value = 99; SbClaim(); SbSet(M, "mover.sims3"); sSgPrePaged.Add(5); Simulator.CurrentTask.Value = me; };
            Action<string, bool, Action> late = delegate(string row, bool saveAs, Action arm)
            {
                Simulator.CurrentTask.Value = 41; SbClaim(); sSgPrePaged.Add(5); arm();
                int files = SepWorld.Files.Count; if (saveAs) SepWorld.Typed = "Old";
                new SeparateSaveHook().SaveHook(false, saveAs);
                Ok(M.SaveName == "mover.sims3" && SepWorld.Files.Count == files && sSgPrePaged.Count > 0, "late owner, " + row + ": got " + M.SaveName + " files=" + (SepWorld.Files.Count - files) + " paged=" + sSgPrePaged.Count);
                CloudedIc.OnCarry = null; CloudedIc.Fail = false; SepWorld.InSync = null; SepWorld.WriteFails = false; sSgPrePaged.Clear();
                SbRelease(true); Simulator.CurrentTask.Value = 99; SbRelease(true); Simulator.CurrentTask.Value = 41;
            };
            Action<string> old = delegate(string why) { New(why); sOut.Add(9); Sims3.Gameplay.GameStates.LoadFileName = "Old.sims3"; M.SaveName = "Old.sims3"; };
            old(""); late("hung in the copy", false, delegate { CloudedIc.Fail = true; CloudedIc.OnCarry = delegate { CloudedIc.OnCarry = null; mover(); }; });
            old(""); late("failed write", false, delegate { CloudedIc.Fail = true; SepWorld.InSync = delegate { mover(); SepWorld.WriteFails = true; }; });
            // SbRun listed the late save again (SbLateRetry): the hook adds no failure to that notice
            foreach (bool listed in new[] { true, false })
            {
                old(""); late("failed write, listed " + listed, false, delegate { CloudedIc.Fail = true; SepWorld.InSync = delegate { mover(); SepWorld.WriteFails = true; if (listed) sSbRelisted = 41; }; });
                Ok((sNotice == CloudedSaveGuardCore.kSepFailed) == !listed, "late, listed " + listed + ": got " + sNotice); sSbRelisted = 0;
            }
            New("lot"); late("kept file", true, delegate { SepWorld.InSync = delegate { mover(); SepWorld.WriteFails = true; }; });
            New("lot"); late("hung in the second write", true, delegate { SepWorld.InSync = delegate { SepWorld.InSync = delegate { mover(); SepWorld.WriteFails = true; }; }; });
            old(""); sNotice = null; late("refused and late", false, delegate { SepWorld.InSync = delegate { SaveRun.SepKeepOld(41); mover(); SepWorld.WriteFails = true; }; }); Ok(sNotice == CloudedSaveGuardCore.kSepFailed, "a refused save of a late owner is told");
            CopyFirst();
            LockedOld();
            NewNameFails();
            Instantiator.kCloudedSeparateSave = false; CloudedSaveGuardCore.Separate = false; ApplySeparateSave();
            Ok(CloudedSaveGuardCore.Separate, "switch off, save guard armed: a new name is still possible");
            sCbSaveHooked = false; CloudedSaveGuardCore.Separate = false; ApplySeparateSave(); Ok(!CloudedSaveGuardCore.Separate, "switch off, no save guard: not installed");
            sCbSaveHooked = true; Instantiator.kCloudedSeparateSave = true; CloudedSaveGuardCore.Separate = false;
            TenAutosaves();
            RetryWaits();
            if (sFails == 0) Console.WriteLine("sepsave ok (" + sN + " checks)");
            return sFails;
        }
    }
}
