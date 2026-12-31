// Saves at once: the real SbRun / SbRunRedo / SbRunTwice / SbRunOnce (cut out of CloudedSaveBarrier.cs by run.ts) with the real
// SaveGate, SaveBarrierCore, CloudedSaveGuardCore (SaveRun) and the real per-save accessors and CarryOn lines (run.ts copies them), on
// a model world. Every save is its own thread but only one runs at a time, as game tasks do: it parks at a yield until Resume.
using System;
using System.Collections.Generic;
using System.Threading;

namespace Sims3.SimIFace
{
    public class ResetException : Exception { }
    public static class LoadSaveManager { public enum eLoadSaveErrorCode { kOtherError = 1, kPreSaveCallbackFailure = 11 } }
}
public static class Simulator
{
    public struct Task { public ulong Value; }
    [ThreadStatic] public static ulong Id;   // every model save is its own game task
    public static Task CurrentTask { get { Task t; t.Value = Id; return t; } }
    public static bool CheckYieldingContext(bool b) { return true; }
    public static Ts3Fixes.SaveBarrierCore.Act OnSleep; public static void Sleep(uint n) { if (OnSleep != null) OnSleep(); }
}

namespace Ts3Fixes
{
    public static class Instantiator { public static bool kCloudedSavePageInFirst = true, kCloudedCarrySave = true; }
    public static class CloudedIc { public static int Version() { return CloudedCarryCore.kIcVersion; } public static int sCopy = 1, sAside = -1; public static string sFrom = ""; public static int sMoved; public static int KeepFrom(string save) { sFrom = save; return 1; } public static int Carry(int a, uint b, uint c) { if (a == 19) return sCopy; if (a != 25) return 0; if (sAside == 1) sMoved++; return sAside; } public static uint PageInCost(int a) { return 0; } }
    public class ClearNpcCore
    {
        public delegate uint Run();
        public uint GoRun(System.Collections.Generic.List<ulong> lost, string name, object carry, Run ea, out int res) { if (Fixes.sGoFails) { res = -1; return 11; } res = 1; Fixes.GoLost(lost); if (NoCopy) { res = -1; return 2; } return ea(); }
        public static bool NoCopy;
        public void Written() { }
        public static string GoText(string n, bool copied) { return n; }
        public static string WroteText(string n) { return n; }
    }

    public static partial class Fixes
    { static bool sThEdit;
        // the model world
        static bool sLotOut;                              // one born lot that is out and stays out
        static readonly List<string> sWritten = new List<string>(), sNotices = new List<string>(), sFiles = new List<string>(), sCopied = new List<string>();
        static readonly Dictionary<string, string> sSaw = new Dictionary<string, string>(), sReport = new Dictionary<string, string>();
        [ThreadStatic] static string sRunning;                           // the save whose own code runs now (info is its own in EA too)
        static string sThrowAt, sThrowArmed, sHoldStuck, sFailAt; static Action sInWrite;
        static readonly List<string> sWantCopy = new List<string>(), sWantGo = new List<string>(), sWantCarry = new List<string>(), sDrain = new List<string>();
        static string sArm;                                              // the native's one-shot order for the next write
        delegate void Act();

        // the game side of SbRun; what is per save is in SaveRun (the accessor lines run.ts copies), the rest is shared as in the game
        static string sCnAsked;
        static bool sSbTravel, sSbDead, sSaveBarrier, sSgOff;
        static int sCnAttempt, sSbPassN, sClock;
        static readonly ClearNpcCore sCn = new ClearNpcCore();
        static Dictionary<ulong, List<string>> sRcSaved = new Dictionary<ulong, List<string>>(), sRcSavedPose = new Dictionary<ulong, List<string>>();
        static ulong sRcSavedGuid;
        static long sRcSavedTicks;
        static readonly List<ulong> sCarry = new List<ulong>();
        static ulong Id(string s) { return (ulong)s[0]; }
        public static void GoLost(List<ulong> lost) { sSaw[sRunning + " lost"] = lost == null ? "none" : ((char)lost[0]).ToString(); }

        static void CnApply(string name, bool gone) { sCnName = name; sSgName = sNoName ? "" : (name ?? "").ToLowerInvariant(); CloudedSaveGuardCore.TargetGone = gone; }
        static bool sListBroken;
        static bool CnExists(string name) { if (sListBroken) throw new InvalidOperationException("list"); return sFiles.Contains(name); }
        static bool CnOn() { return false; }
        static bool HhbOn() { return false; }
        static bool ShortcutOn(string s) { return s == "cloudedcarrysave"; }
        static bool CslNative() { return true; }
        static bool sThOff; static bool ThOn() { return !sThOff; }   // sThOff: the travel hold is off (kCloudedTravelHold, no native)
        static bool ThTry(string kind) { return sHoldStuck != sRunning; }   // the real one never fails: a false here proves no move is stopped on it
        static void ShortcutLog(string s) { }
        static void DiagLine(string s) { if (s.StartsWith("save-report:")) sReport[sRunning] = s; }
        static void SgNotice(string s) { sNotices.Add(s); }
        static void SgUnsureWritten() { }
        static readonly List<ulong> sStillOut = new List<ulong>(); static List<ulong> SgOut() { return sStillOut; }
        static void SgNotWritten() { SaveRun.Cur.sSgKeepOld = true; SgNotice(kSgNotSaved); }
        static void SaveFreeze(string why) { sSaveBarrier = true; }
        static void CbListRetry() { }
        static string SgSaveKind() { return CloudedSaveGuardCore.kGame; }
        static void SaveThaw() { if (!sSbTravel && !SaveGate.Shared()) sSaveBarrier = false; }
        static bool SbBusy() { return SaveGate.Busy(Environment.TickCount); } static bool sIsLate; static bool SbLate() { return sIsLate; } const string kSbNotMade = "not made"; static readonly List<string> sTold = new List<string>(); static void SbTellLate(string t = null) { sTold.Add(t); } static void SbDrop() { } static void SbRestore() { } static int sSbBroken; struct SbOwner { public ulong Value; } static SbOwner sSbBy;
        static void SgManifestTell() { }
        static bool sOff; static bool SbSaveOff() { return sOff; }
        static string sLate; static string sSaveName, sSbOwedName;   // OptionsModel.SaveName: the save asked for last
        static void SbOwe(string kind, string name) { sSbOwedName = name; }
        static readonly List<string> sLater = new List<string>();
        static bool SbQueueLater(string name, bool saveAs, bool newName) { sLater.Add((newName ? "new:" : "") + (name ?? "?")); return true; }
        static bool SbLent() { return false; } static string SbAsked() { return CloudedSaveGuardCore.File(sSaveName); } static string SbTarget(bool useSaveName) { return SbAsked(); }
        static void SbDestroyed(string kind, string want) { sSaw["owed"] = want ?? "?"; }
        static void CarryRedoRefuse(uint r, int c, int b) { }
        static int CslDeferCount() { return 0; }
        static long CbNowUs() { return 0; }
        static void SgDisarm() { sArm = null; }
        // the steps around the write, in order, per save (the barrier's flushes, the de-sim pass, our interactions out around EA's own write)
        static void Step(string w) { string k = sRunning + " steps"; sSaw[k] = (sSaw.ContainsKey(k) ? sSaw[k] + " " : "") + w; }
        static void SoOut() { Step("so-out"); }
        static void SoBack() { Step("so-back"); }
        // as DesimSave.cs: the flags are cleared, the drain yields, then only what this save needs is set
        static string DsBeforeSave(bool travel, string kind)
        {
            sCnCopy = sCnGo = false; sCnGoRes = 0; sCnWarn = null; Step("ds");
            if (sDrain.Contains(sRunning)) Park();
            if (sWantDv.Contains(sRunning)) sDvList.Add(sRunning);
            if (sWantRefuse.Contains(sRunning)) return "a Sim";
            if (sWantCopy.Contains(sRunning)) sCnCopy = true;
            if (sWantGo.Contains(sRunning)) { sCnGo = true; sCnLostNow = new List<ulong> { Id(sRunning) }; }
            return sCnCopy || sCnGo ? "a Sim" : null;
        }
        static int sRefusedTexts;
        static void DsRefuse(string names) { sRefusedTexts++; }
        static string SgTripSave() { return "trip.sims3"; }
        public static int sToldN;
        static void DsTold() { sToldN++; }
        public static bool sGoFails;
        static bool sFollows;   // a new name can still follow (a SaveHook save)
        static bool SgNewNameFollows(string kind) { return sFollows; }
        static readonly List<string> sDvList = new List<string>(), sWantDv = new List<string>(), sWantRefuse = new List<string>();   // the shared direct-save list
        static void DvClear() { sDvList.Clear(); }
        // not under test here: urn destroy at the write and the cleanup after a throwing DsBeforeSave; the scene/bus/parked flushes only
        // as steps (each runs once, before DsBeforeSave)
        static bool BuDestroyDoomed() { return false; }
        static void BuSaveAttach() { }
        static void ScnTravelShow() { }
        static void ScnSaveFlush() { Step("scene"); }
        static void FsbSaveFlush() { Step("bus"); }
        static void FpSaveFlush() { Step("parked"); }
        static bool DsCheckThrew(string what, Exception x, bool household) { Console.WriteLine("FAIL [" + sRow + "] " + what + " threw " + x); sBad++; return true; }
        static void LsRecordThrown() { }
        static void DsThrowCleanup() { }
        static string DvRecheck(bool b, bool move, bool there, string kind) { return sWantUnmade.Contains(sRunning) ? "Ann" : null; }
        static readonly List<string> sWantUnmade = new List<string>();
        static int SbSims() { return 1; }
        static uint DsWriteLinked(SaveBarrierCore.Write w) { return w(); }
        static object CnCarry() { return null; }
        static uint CnCopy(SaveBarrierCore.Write ea)
        {
            sArm = "copy-only of " + sRunning;
            if (sThrowArmed == sRunning) throw new Sims3.SimIFace.ResetException();
            sCopied.Add(sRunning); sArm = null; return 11;
        }
        static bool sNoNative, sNoName;
        static bool CbLive() { return !sNoNative; }
        static void RsSaveCheck() { }
        static int sSgAskShort, sSgAskNoScript, sSgAskUrn, sSgAskThrew;
        // as CloudedSaveGuard.cs SgOutRefuse: judged as a write (sSgWrite), a lot out refuses nothing and goes to the copy list; else it
        // refuses and the player is told the save was not made (rule 12-27: never at the write)
        const string kLotRefused = "Not saved: these lots could not be loaded back";
        static bool CslSaveRefuse(bool travel, string kind, bool notSettled)
        {
            bool r = sLotOut && !CloudedSaveGuardCore.Written(travel, kind) && !SaveRun.Cur.sSgWrite;
            if (r) SgNotice(kLotRefused); else if (sLotOut) sSaw[sRunning + " lot"] = "kept for the copy";
            return r;
        }
        static bool SgRefuse(bool travel, string kind) { return false; }
        static bool BuSaveRefuse(bool travel, string kind) { return false; }
        static uint SgManifestWrite(bool travel, string kind, SaveBarrierCore.Write w) { return w(); }
        static uint SgKeepWrite(bool travel, string kind, SaveBarrierCore.Write w) { return w(); }
        static uint FcL1SaveWrite(SaveBarrierCore.Write w) { return w(); }
        static void RcSaveBegin() { sRcSaved.Clear(); }
        static void SmmSave(bool travel) { }
        static void SgBegin() { sSgT0 = 0; }
        static bool SbPass(bool travel, List<ulong> paged)
        {
            string me = sRunning;
            sSgT0 = ++sClock; sSbPagedIn[Id(me)] = me;
            if (sWantCarry.Contains(me)) sCarry.Add(Id(me));
            sSaw[me + " carry-on"] = CarryOn().ToString();
            int t0 = sSgT0; bool move0 = sSgMove;
            List<ulong> warn = new List<ulong> { Id(me) };
            Dictionary<ulong, List<string>> saved = new Dictionary<ulong, List<string>>();
            bool redo = me == "A";
            sCnGoRes = (int)Id(me); sCnWarn = warn; sSgSaved = saved; sCarryRedo = redo;
            if (!sDrain.Contains(me)) Park();
            if (sCnGoRes != (int)Id(me) || sCnWarn != warn || sSgSaved != saved || sCarryRedo != redo) { Console.WriteLine("FAIL [" + sRow + "] " + me + " reads another save's per-save row"); sBad++; }
            sCarryRedo = false;
            sSaw[me + " wait-start"] = sSgT0 == t0 && sSgMove == move0 ? "own" : "other";
            if (sThrowAt == me) throw new Sims3.SimIFace.ResetException();
            return false;
        }
        static void SbNotSettled(int n) { }
        static void DsWatchTick(bool b) { }
        static void SmmCost(int a, object b) { }
        static void SbSnapshot(bool travel, string kind, List<ulong> paged) { sRcSaved[1] = new List<string> { sRunning }; }
        static int SbNet() { return 0; }
        static void CbSnapClear() { }
        static void CslAlarmRepark() { }
        static void ScAfterSave(List<ulong> paged, bool travel, uint r, double ms) { }
        static int CarryBroke() { return 0; }
        static void CarryReset() { sCarry.Clear(); }

        sealed class Task
        {
            public string Name; public Thread T; public uint Result = 99;
            public readonly AutoResetEvent Parked = new AutoResetEvent(false), GoOn = new AutoResetEvent(false);
        }
        [ThreadStatic] static Task sTask;
        static void Park()
        {
            int y = SaveRun.Yield();
            try
            {
                sTask.Parked.Set();
                if (!sTask.GoOn.WaitOne(10000)) throw new InvalidOperationException("never resumed");
            }
            finally { SaveRun.Back(y); }
        }
        // runs the save until its yield (or its end, when it is refused before one)
        static Task Start(string name, bool travel, string kind, bool unnamed = false)
        {
            Task k = new Task { Name = name };
            k.T = new Thread(delegate()
            {
                sTask = k; sRunning = name; sCnAsked = unnamed ? null : name; sSaveName = sLate ?? name; Simulator.Id = name[0];
                try
                {
                    k.Result = SbRun(travel, kind, delegate
                    {
                        sWritten.Add(name); Step("write");
                        sSaw[name] = sCnName + (CloudedSaveGuardCore.TargetGone ? " gone" : "") + (CloudedSaveGuardCore.MoveCancels ? " cancels" : "") + (sSgMove ? " move" : "") + (sArm != null ? " ARMED " + sArm : "") + " carried=" + sCarry.Count;
                        sSaw[name + " alarms"] = sDvList.Count.ToString();
                        if (sInWrite != null) sInWrite();
                        return name == sFailAt ? 11u : 0u;
                    });
                }
                catch (Sims3.SimIFace.ResetException) { k.Result = 1; }
                catch (Exception x) { Console.WriteLine("FAIL " + name + " threw " + x); sBad++; }
                finally { k.Parked.Set(); }
            });
            k.T.IsBackground = true; k.T.Start();
            k.Parked.WaitOne(10000);
            return k;
        }
        static void Resume(Task k) { k.GoOn.Set(); if (!k.T.Join(10000)) { Console.WriteLine("FAIL " + k.Name + " hangs"); sBad++; } }

        static int sBad;
        static string sRow;
        static void World(string row)
        {
            sRow = row;
            SaveGate.Reset(); sWritten.Clear(); sNotices.Clear(); sFiles.Clear(); sCopied.Clear(); sRcSaved.Clear(); sSaw.Clear(); sReport.Clear();
            sLater.Clear(); sWantCopy.Clear(); sWantGo.Clear(); sWantCarry.Clear(); sDrain.Clear(); sCarry.Clear(); sDvList.Clear(); sWantDv.Clear(); sWantRefuse.Clear(); SaveRun.Cur = new SaveRun();
            sWantUnmade.Clear(); sFollows = false; CloudedIc.sCopy = 1; CloudedIc.sAside = -1; CloudedIc.sMoved = 0; sNoNative = sNoName = sThOff = false; SepKept.Agreed("A"); SepKept.Agreed("B");
            sIsLate = false; sFiles.Add("A"); sFiles.Add("B"); sFiles.Add("C"); sLotOut = false; sThrowAt = sThrowArmed = sArm = sHoldStuck = sFailAt = null; sInWrite = null; sSgMoveRedo = 0; SaveRun.MoveReset();
            // a waiting save cannot sleep here (as outside a task), so its wait is over at once and the 30 s are not spent
            Simulator.OnSleep = delegate { throw new InvalidOperationException(); };
            sSaveBarrier = sSbTravel = false;
        }
        static string Saw(string key) { string v; return sSaw.TryGetValue(key, out v) ? v : "nothing"; }
        static void Is(string what, string got, string want) { if (got != want) { Console.WriteLine("FAIL [" + sRow + "] " + what + ": " + got + ", want " + want); sBad++; } }
        static void Check(string what, bool ok) { Is(what, ok.ToString(), "True"); }
        static void Own(string s, string state)
        {
            Is(s + " at its write", Saw(s), state);
            Is(s + " wait start", Saw(s + " wait-start"), "own");
            string r; if (!sReport.TryGetValue(s, out r)) r = "";
            Check(s + " report names only its own page-in: " + r, r.Contains("pagedin=1 ") && r.EndsWith(":" + s));
        }

        public static int Main()
        {
            string g = CloudedSaveGuardCore.kGame, m = CloudedSaveGuardCore.kMove, t = "travel save";
            Task a, b;

            // gone = not listed; a list that cannot be read is never "gone"
            World("first save of a new name"); a = Start("N", false, g); Resume(a); Check("new name is gone: " + Saw("N"), Saw("N").Contains(" gone"));
            World("unreadable save list"); sListBroken = true; a = Start("A", false, g); Resume(a); sListBroken = false; Check("the file counts as there: " + Saw("A"), Saw("A").StartsWith("A") && !Saw("A").Contains(" gone"));

            // an unnamed save asks about the last named file itself, never the previous save's "gone"
            World("unnamed save after a first save of a new name"); a = Start("N", false, g); Resume(a); sFiles.Add("N"); b = Start("A", false, g, true); Resume(b); Check("the written file is not gone: " + Saw("A"), Saw("A").StartsWith("N") && !Saw("A").Contains(" gone"));
            World("world quit"); a = Start("N", false, g); Resume(a); SaveRun.MoveReset(); Check("no name reaches another town", SaveRun.Cur.sCnName == null && !CloudedSaveGuardCore.TargetGone);

            // a save over an old file settles once before its own run starts (SgCopyFirst): its report counts those lots too, the next save's does not
            World("a lot paged in before the save"); SaveRun.Pre['Z'] = "save";
            a = Start("A", false, g); Resume(a); b = Start("B", false, g); Resume(b);
            Check("A counts it: " + sReport["A"], sReport["A"].Contains("pagedin=2 ") && sReport["A"].Contains(":save"));
            Check("B does not: " + sReport["B"], sReport["B"].Contains("pagedin=1 "));
            World("a page-in that failed"); sStillOut.Add('Z'); SaveRun.Pre['Z'] = "save"; a = Start("A", false, g); Resume(a); sStillOut.Clear();
            Check("a lot that is still out is not counted: " + sReport["A"], sReport["A"].Contains("pagedin=1 ") && !sReport["A"].Contains(":save"));

            // a direct SaveGame skips OptionsModel's flushes: the barrier runs the scene, bus and parked flushes before the de-sim pass makes
            // the taken Sims again, and takes our queued interactions out around EA's own write only (SaveOwn.cs)
            foreach (bool travel in new[] { false, true })
            {
                World("steps around the write, " + (travel ? "travel" : "game") + " save"); a = Start("A", travel, travel ? t : g); Resume(a);
                Is("steps", Saw("A steps"), "scene bus parked ds so-out write so-back");
            }

            // rule 12-27: a lot that stays out never refuses the save at its write; it goes to the copy list (SgWriteJudge)
            World("a lot out at the write"); sLotOut = true;
            a = Start("A", false, g); Resume(a);
            Check("written: " + a.Result, a.Result == 0 && sWritten.Contains("A"));
            Check("no refusal told: " + string.Join(" | ", sNotices.ToArray()), !sNotices.Contains(kLotRefused));
            Is("the lot goes to the copy list", Saw("A lot"), "kept for the copy");

            // a kept name (docs/1061) refuses a town move's save with a new name to follow: the move reads as refused, else MoveHook
            // finds no refusal and the move goes on with the town unsaved
            foreach (string row in new[] { "save", "move" })
            {
                World("kept name, new name follows, " + row); sFollows = true; SepKept.Keep("A", "a0");
                SaveRun.SepBegin('A'); a = Start("A", false, row == "move" ? m : g); Resume(a);
                SaveRun run = SaveRun.SepTake('A');
                Check("refused, nothing written: " + a.Result, a.Result == 11 && !sWritten.Contains("A"));
                Check("written under a new name", run != null && run.sSgKeepOld);
                Is("the move reads as refused", SaveRun.MoveTake('A').ToString(), (row == "move").ToString());
                SepKept.Agreed("A");
            }

            // a hung save whose claim was dropped and that then throws: tried again under a new name all the same, once
            World("a late save that throws"); sThrowAt = "A";
            a = Start("A", false, g); sIsLate = true; Resume(a); sIsLate = false;
            Check("thrown, nothing written: " + a.Result, a.Result == 1 && sWritten.Count == 0);
            Is("tried again under a new name", string.Join(",", sLater.ToArray()), "new:A.sims3");
            Is("told once", sNotices.Count.ToString(), "1");

            // the move hook reads its own save's answer: a second town move, refused by the hold while the first runs
            foreach (bool aFails in new[] { false, true })
            {
                World("two town moves, A " + (aFails ? "throws" : "is written")); if (aFails) sThrowAt = "A";
                a = Start("A", false, m); sHoldStuck = "B"; b = Start("B", false, m);
                Resume(a);
                Resume(b);
                Check("B written", b.Result == 0 && sWritten.Contains("B"));
                Check("B's move goes on", !SaveRun.MoveTake('B'));
                Is("A's move is stopped", SaveRun.MoveTake('A').ToString(), aFails.ToString());
                Check("read once", !SaveRun.MoveTake('B'));
                Check("A's answer is read once", !SaveRun.MoveTake('A'));   // a stopped move taken twice would stop the next move too
            }
            World("a move running, then a normal save");
            a = Start("A", false, m); b = Start("B", false, g); Resume(b);
            Check("a normal save has no move answer", !SaveRun.MoveTake('B'));
            Check("the unfinished move reads as refused", SaveRun.MoveTake('A'));
            Resume(a);

            // a move's failed write arms the separate save's redo, once: not after MoveRedo, not for a normal save
            foreach (string row in new[] { "move fails", "move written", "save fails", "second try fails" })
            {
                World(row); sFailAt = row == "move written" ? null : "A"; sSgMoveRedo = row == "second try fails" ? 'A' : 0UL;
                SaveRun.SepBegin('A'); a = Start("A", false, row == "save fails" ? g : m); Resume(a);
                SaveRun run = SaveRun.SepTake('A'); SaveRun.MoveTake('A');
                Is("redo armed", (run.sSgKeepOld && run.sSgMoveFailed).ToString(), (row == "move fails").ToString());
            }

            // the old-save copy fails on a go-on save, move or game save: not written over, no refusal text, handed to SaveHook with
            // the Sim (rule 12-27; SepSaveTest "a Sim and the new name: one notice" holds what the player then reads)
            foreach (string row in new[] { "move", "save" })
            {
                World("go-on copy fails, " + row); sFollows = true; sWantGo.Add("A"); ClearNpcCore.NoCopy = true; sRefusedTexts = 0;
                a = Start("A", false, row == "move" ? m : g); Resume(a); SaveRun.MoveTake('A');
                Is("refusal texts", sRefusedTexts.ToString(), "0");
                Check("old save untouched: " + a.Result, a.Result != 0 && !sWritten.Contains("A"));
                Check("new name asked, Sim handed on: " + SaveRun.Cur.sSgSimOut, SaveRun.Cur.sSgKeepOld && SaveRun.Cur.sSgSimOut == "a Sim");
                sWantGo.Remove("A"); ClearNpcCore.NoCopy = false;
            }

            // the options menu's second save: waits for the first; still running after the wait it is refused and told
            World("options save, the first ends in its wait");
            a = Start("A", false, g);
            Simulator.OnSleep = delegate { Simulator.OnSleep = delegate { throw new InvalidOperationException(); }; Resume(a); };
            Check("goes on", !SbOptionsRefused(true, false)); Check("A written", sWritten.Contains("A")); Check("no notice", sNotices.Count == 0);
            World("options save, the first still runs");
            a = Start("A", false, g);
            Check("refused", SbOptionsRefused(true, false)); Check("told", sNotices.Count == 1);
            Is("listed under its name", string.Join(",", sLater.ToArray()), CloudedSaveGuardCore.File(sSaveName) ?? "?");
            Resume(a);

            // name, gone target, town move, wait start, paged-in list: each save keeps its own, whoever resumes first, B throwing too
            foreach (string order in new[] { "A first", "B first", "B throws, A first", "B throws first" })
            {
                World(order + ", travel A under gone-target B"); sFiles.Remove("B");
                if (order.StartsWith("B throws")) sThrowAt = "B";
                a = Start("A", true, t); b = Start("B", false, g);
                if (order.EndsWith("A first")) { Resume(a); Resume(b); } else { Resume(b); Resume(a); }
                Own("A", "A carried=0");
                if (sThrowAt == null) Own("B", "B gone move carried=0"); else Check("B not written", !sWritten.Contains("B"));

                World(order + ", town move A under travel B");
                if (order.StartsWith("B throws")) sThrowAt = "B";
                a = Start("A", false, m); b = Start("B", true, t);
                if (order.EndsWith("A first")) { Resume(a); Resume(b); } else { Resume(b); Resume(a); }
                Own("A", "A cancels carried=0");
                if (sThrowAt == null) Own("B", "B carried=0");
            }

            // a save gone over is never written over the newer one while that runs; after it: covered, or written once more
            foreach (bool aFirst in new[] { true, false })
            {
                World("gone over, " + (aFirst ? "A" : "B") + " first"); sFiles.Remove("B"); sLotOut = true;
                a = Start("A", false, g); b = Start("B", false, g);
                if (aFirst) { Resume(a); Resume(b); } else { Resume(b); a.GoOn.Set(); a.Parked.WaitOne(10000); Resume(a); }   // A settles twice
                Check("B written", b.Result == 0 && sWritten.Contains("B"));
                if (aFirst) { Check("B still running: A not written, told", a.Result == 11 && !sWritten.Contains("A") && sNotices.Count > 0); continue; }
                Check("another file: A written after B, no failure told", a.Result == 0 && sWritten.Contains("A") && !sNotices.Contains(CloudedSaveGuardCore.kBusyNotice));
            }
            // save A waits behind B, which has another name, then a trip: what is owed is A, never B
            World("gone over, a trip while A waits"); sFiles.Remove("B"); sLotOut = true;
            a = Start("A", false, g); b = Start("B", false, g);
            Simulator.OnSleep = delegate { throw new Sims3.SimIFace.ResetException(); }; Resume(a);
            Simulator.OnSleep = delegate { throw new InvalidOperationException(); }; Resume(b);
            Check("destroyed wait owes A", sSaw.ContainsKey("owed") && sSaw["owed"] == "A.sims3" && !sWritten.Contains("A"));
            // info.ID is the request's own file; SaveName may be another by the time SbRun runs
            World("a trip while A waits, SaveName already another"); sFiles.Remove("B"); sLotOut = true; sLate = "Z";
            a = Start("A", false, g); b = Start("B", false, g); sLate = null;
            Simulator.OnSleep = delegate { throw new Sims3.SimIFace.ResetException(); }; Resume(a);
            Simulator.OnSleep = delegate { throw new InvalidOperationException(); }; Resume(b);
            Check("destroyed wait owes info.ID", sSaw.ContainsKey("owed") && sSaw["owed"] == "A.sims3");
            World("info.ID with .sims3"); sFiles.Remove("B"); sFiles.Add("A.sims3"); sLotOut = true; sLate = "Z";
            a = Start("A.sims3", false, g); b = Start("B", false, g); sLate = null;
            Simulator.OnSleep = delegate { throw new Sims3.SimIFace.ResetException(); }; Resume(a);
            Simulator.OnSleep = delegate { throw new InvalidOperationException(); }; Resume(b);
            Check("info.ID with .sims3 owes the same file", sSaw.ContainsKey("owed") && sSaw["owed"] == "A.sims3");
            World("gone over, saving off at A's second write"); sFiles.Remove("B"); sLotOut = true; sSbOwedName = null;
            a = Start("A", false, g); b = Start("B", false, g); Resume(b); a.GoOn.Set(); a.Parked.WaitOne(10000); sOff = true; Resume(a); sOff = false;
            Check("held write owes A", sSbOwedName == "A.sims3" && !sWritten.Contains("A"));
            World("background save gone over, the newer one still running"); sFiles.Remove("B"); sLotOut = true;
            a = Start("A", false, CloudedSaveGuardCore.kBackground); b = Start("B", false, g); Resume(a); Resume(b);
            Check("background A not written: told too", a.Result == 11 && !sWritten.Contains("A") && sNotices.Contains(CloudedSaveGuardCore.kBusyNotice));
            Check("a background save is not listed", sLater.Count == 0);
            World("gone over, B first, C still running"); sFiles.Remove("B"); sLotOut = true;
            a = Start("A", false, g); b = Start("B", false, g); sFiles.Remove("C"); Task c2 = Start("C", false, g); Resume(b); Resume(a);
            Check("A not written over C, told", a.Result == 11 && !sWritten.Contains("A") && sNotices.Count > 0);
            Check("A keeps the keep data of B's good save", sRcSaved.ContainsKey(1) && sRcSaved[1][0] == "B");
            Is("A is tried again under a new name", string.Join(",", sLater.ToArray()), "new:A.sims3");
            Resume(c2);
            World("gone over twice"); sFiles.Remove("B"); sLotOut = true;
            a = Start("A", false, g); b = Start("B", false, g); Resume(b); a.GoOn.Set(); a.Parked.WaitOne(10000);
            sFiles.Remove("C"); c2 = Start("C", false, g); Resume(c2); a.GoOn.Set(); a.Parked.WaitOne(10000); Resume(a);
            Check("A gone over twice: still written after C, no failure told", a.Result == 0 && sWritten.Contains("A") && !sNotices.Contains(CloudedSaveGuardCore.kBusyNotice));
            World("a hung save whose claim was dropped");
            a = Start("A", false, g); sIsLate = true; Resume(a); sIsLate = false;
            Check("late: nothing written by it", a.Result == 11 && sWritten.Count == 0);
            Is("late: tried again under a new name", string.Join(",", sLater.ToArray()), "new:A.sims3");
            // hung inside EA's write, which then fails with a trip on by then: listed for a new name, one notice
            World("late in EA's write, saving off by then"); sFailAt = "A"; sInWrite = delegate { sIsLate = sOff = true; };
            a = Start("A", false, g); Resume(a); sIsLate = sOff = false;
            Is("tried again under a new name", string.Join(",", sLater.ToArray()), "new:A.sims3");
            Is("told once", sNotices.Count.ToString(), "1");
            foreach (bool trip in new bool[] { false, true })
            {   // the other side: a move or trip is told, never tried again
                World("a hung " + (trip ? "trip" : "move") + " whose claim was dropped"); sTold.Clear();
                a = Start("A", trip, trip ? g : CloudedSaveGuardCore.kMove); sIsLate = true; Resume(a); sIsLate = false;
                Check("late " + (trip ? "trip" : "move") + ": nothing written, not tried again", a.Result == 11 && sWritten.Count == 0 && sLater.Count == 0);
                Is("late " + (trip ? "trip" : "move") + ": told", string.Join(",", sTold.ToArray()), "not made");
            }

            World("gone over by a save of the same file");
            a = Start("A", false, g); sFiles.Remove("A"); b = Start("A", false, g); Resume(b); Resume(a);   // B: target gone, so it goes over A
            Check("covered: done, written once, nothing told", a.Result == 0 && b.Result == 0 && sWritten.Count == 1 && sNotices.Count == 0);
            World("travel B over a game save with a lot out, B throws"); sLotOut = true; sThrowAt = "B";
            a = Start("A", false, g); b = Start("B", true, t); Resume(a); Resume(b);
            Check("A refused, nothing written", a.Result == 11 && sWritten.Count == 0);
            World("B refused while A runs");
            a = Start("A", false, g); b = Start("B", false, g);
            Check("B refused", b.Result == 11 && !sWritten.Contains("B"));
            Check("B listed for after A", sLater.Count == 1);
            Resume(a);
            Check("A written", a.Result == 0 && sWritten.Contains("A"));

            // carry marks: the running saves' together
            foreach (bool throws in new[] { false, true })
            {
                World("carry marks, B " + (throws ? "throws" : "finishes")); sWantCarry.Add("A"); if (throws) sThrowAt = "B";
                a = Start("A", true, t); b = Start("B", true, t); Resume(b); Resume(a);
                Is("A at its write", Saw("A"), "A carried=1");
                Is("A alone carries", Saw("A carry-on"), "True");
                Is("B beside A carries", Saw("B carry-on"), "False");
                Check("the last save drops the marks", sCarry.Count == 0);
            }

            // the direct-save alarms: a save on top that returns first leaves the running save's
            foreach (bool refused in new[] { false, true })
            {
                World("alarms, B " + (refused ? "refused" : "written")); sWantDv.Add("A"); if (refused) { sWantRefuse.Add("B"); sFollows = true; }
                a = Start("A", true, t); b = Start("B", !refused, refused ? CloudedSaveGuardCore.kGame : t); Resume(b); Resume(a);
                if (refused) Check("B not written over", b.Result == 11 && !sWritten.Contains("B"));
                Is("A's alarms at its write", Saw("A alarms"), "1");
                Check("the last save clears them", sDvList.Count == 0);
            }

            // the guard on a refused save's DvClear. SbLent() is stubbed false here, so this tests the guard, not a real game sequence
            World("refused A under move B"); sDrain.Add("A"); sWantRefuse.Add("A"); sWantDv.Add("B"); sFollows = true;
            a = Start("A", false, CloudedSaveGuardCore.kGame); b = Start("B", false, CloudedSaveGuardCore.kMove);
            Resume(a); Check("A refused", a.Result == 11); Resume(b); Is("B's alarms", Saw("B alarms"), "1");

            // the same guard for a town move refused for a Sim that cannot be put back (SbMoveLost) under another save
            World("refused move A under move B"); sDrain.Add("A"); sWantRefuse.Add("A"); sWantDv.Add("B");
            a = Start("A", false, CloudedSaveGuardCore.kMove); b = Start("B", false, CloudedSaveGuardCore.kMove);
            Resume(a); Check("A refused, not written: " + a.Result, a.Result == 1 && !sWritten.Contains("A")); Resume(b); Is("B's alarms", Saw("B alarms"), "1");

            // a town move with a Sim that cannot be put back: refused, the old save not written over, and its redo writes under a new
            // name, with the travel hold on or off (off, no MoveBegin: only SbMoveLost asks for the new name)
            foreach (bool hold in new[] { true, false })
            {
                World("move with a lost Sim, hold " + (hold ? "on" : "off")); sThOff = !hold; sWantRefuse.Add("A");
                SaveRun.SepBegin('A'); a = Start("A", false, m); Resume(a);
                SaveRun run = SaveRun.SepTake('A'); SaveRun.MoveTake('A');
                Check("refused, not written: " + a.Result, a.Result == 1 && !sWritten.Contains("A"));
                Check("the redo writes under a new name", run != null && run.sSgKeepOld && run.sSgMoveFailed);
            }

            // three deep: the first is not forgotten when the two above it leave
            World("three stacked, first still in"); sWantCarry.Add("A");
            {
                a = Start("A", true, t); b = Start("B", true, t); Task c = Start("C", true, t); Resume(c); Resume(b);
                Resume(a);
                Is("A at its write", Saw("A"), "A carried=1");
            }

            // rule 12-27: a Sim that cannot be put back, or a kept name, never stops a save
            foreach (string how in new[] { "before", "go without a copy", "alarm", "copy-only", "kept name" })
                foreach (bool follows in new[] { true, false })
                    foreach (int copy in new[] { 1, 2, -1 })   // 2 = no older save
                    {
                        World(how + (follows ? ", new name" : ", written over") + ", copy " + copy);
                        sFollows = follows; CloudedIc.sCopy = copy;
                        if (how == "before") sWantRefuse.Add("A");
                        else if (how == "alarm") sWantUnmade.Add("A");
                        else if (how == "kept name") SepKept.Keep("A", "a0");
                        else if (how == "go without a copy") { sWantGo.Add("A"); sGoFails = true; }
                        else { sWantCopy.Add("A"); }
                        Fixes.sToldN = 0;
                        a = Start("A", false, CloudedSaveGuardCore.kGame); Resume(a);
                        sGoFails = false;
                        // finding 1: a Sim notice counts as told, a kept name names no Sim
                        Check("told " + Fixes.sToldN, how == "kept name" || !follows && copy == -1 ? Fixes.sToldN == 0 : Fixes.sToldN > 0);
                        string said = string.Join(" | ", sNotices.ToArray());
                        if (follows) Check("SaveHook is asked to write this same save under a new name", SaveRun.Cur.sSgKeepOld);
                        if (follows && how != "kept name") Check("SaveHook is told who stayed out: " + SaveRun.Cur.sSgSimOut, SaveRun.Cur.sSgSimOut == (how == "alarm" ? "Ann" : "a Sim"));
                        Check("the warning is marked only when told: " + said, SaveRun.Cur.sSgWarned == said.Contains("may be missing"));
                        // the notice with the new name is SaveHook's (SepSaveTest "a Sim and the new name: one notice")
                        if (follows) Check("old save untouched, nothing called saved: " + a.Result + " " + said, a.Result != 0 && !sWritten.Contains("A") && !said.Contains("was saved"));
                        else if (copy == -1)
                        {
                            // finding 2: no copy and no setting aside: never written over, the player is told
                            Check("not written over: " + a.Result + " " + said, a.Result == 11 && !sWritten.Contains("A") && said.Contains("was not changed") && !said.Contains("was saved"));
                        }
                        else
                        {
                            Check("written: " + a.Result, a.Result == 0 && sWritten.Contains("A"));
                            Check("told the truth: " + said, said.Contains("was saved") && said.Contains("A safety copy of your previous save is kept") == (copy == 1) && said.Contains("No safety copy") == (copy == -1));
                        }
                    }

            // finding 2: no copy, but the old save is set aside: written, told
            World("kept name, set aside"); SepKept.Keep("A", "a0"); CloudedIc.sCopy = -1; CloudedIc.sAside = 1;
            a = Start("A", false, CloudedSaveGuardCore.kGame); Resume(a);
            Check("set aside then written: " + a.Result, a.Result == 0 && CloudedIc.sMoved == 1 && string.Join(" ", sNotices.ToArray()).Contains("A safety copy"));
            // rule 12-28: no copy blocks only a write over a named file that exists, with a live native part
            foreach (string how in new[] { "no native", "new name", "empty name" })
            {
                string n = how == "new name" ? "N" : "A";
                World("no copy, " + how); SepKept.Keep(n, "a0"); CloudedIc.sCopy = -1; sNoNative = how == "no native"; sNoName = how == "empty name";
                a = Start(n, false, CloudedSaveGuardCore.kGame); Resume(a); SepKept.Agreed(n);
                Check("never blocked, " + how + ": " + a.Result, a.Result == 0);
            }
            // a Sim lost at the write itself (DvRecheck; the earlier check only tells when the file is gone), no file of that name: a failed copy does not block
            World("no copy, no such save"); sFiles.Remove("A"); sWantUnmade.Add("A"); CloudedIc.sCopy = -1;
            a = Start("A", false, CloudedSaveGuardCore.kGame); Resume(a);
            Check("a warned save to a free name is written: " + a.Result, a.Result == 0 && sWritten.Contains("A"));
            // finding 5: a copy this write already holds counts
            World("copy held"); SepKept.Keep("A", "a0"); CloudedIc.sCopy = -1; SaveRun.SepBegin('A'); SaveRun.SepCopy('A', true, false);
            a = Start("A", false, CloudedSaveGuardCore.kGame); Resume(a); SaveRun.SepTake('A');
            Check("held copy: " + a.Result, a.Result == 0 && !string.Join(" ", sNotices.ToArray()).Contains("No safety copy"));
            // finding 6: the hold writes nothing, so nothing is called saved; a trip copies the save of the trip
            World("hold"); sWantRefuse.Add("A"); sRefusedTexts = 0; a = Start("A", false, CloudedSaveGuardCore.kHold); Resume(a);
            Check("hold, nothing called saved: " + string.Join(" ", sNotices.ToArray()), !string.Join(" ", sNotices.ToArray()).Contains("was saved"));
            Is("hold, a lost Sim: no written or lost notice", sRefusedTexts.ToString(), "0");
            World("trip, lost Sim"); sWantRefuse.Add("A"); sRefusedTexts = 0; a = Start("A", true, "travel"); Resume(a);
            Is("a real trip keeps its notice", sRefusedTexts.ToString(), "1");
            World("trip, kept name"); SepKept.Keep("A", "a0"); CloudedIc.sCopy = -1;
            a = Start("A", true, "travel"); Resume(a);
            Check("trip copies the trip's save, is written, never moved aside: " + CloudedIc.sFrom, CloudedIc.sFrom == "trip.sims3" && a.Result == 0 && CloudedIc.sMoved == 0 && string.Join(" ", sNotices.ToArray()).Contains("No safety copy"));

            // go / copy: B's drain answers must not be A's
            World("copy of B, set during A's drain"); sDrain.Add("A"); sWantCopy.Add("B"); sFollows = true;
            a = Start("A", true, t); b = Start("B", true, t); Resume(a); Resume(b);
            Check("A is written, not turned into a copy", sWritten.Contains("A") && !sCopied.Contains("A"));
            Check("B makes its copy", sCopied.Contains("B"));
            World("go of B, set during A's drain"); sDrain.Add("A"); sWantGo.Add("B"); sFollows = true;
            a = Start("A", true, t); b = Start("B", true, t); Resume(a); Resume(b);
            Is("A goes on without nobody", Saw("A lost"), "nothing");
            Is("B's lost", Saw("B lost"), "B");
            World("both go on, each without its own"); sWantGo.Add("A"); sWantGo.Add("B"); sFollows = true;
            a = Start("A", true, t); b = Start("B", true, t); Resume(a); Resume(b);
            Is("A's lost", Saw("A lost"), "A");
            Is("B's lost", Saw("B lost"), "B");

            // native arm: B throws between its arm and EA's write
            World("stale arm"); sFollows = true; sWantCopy.Add("B"); sThrowArmed = "B";
            a = Start("A", true, t); b = Start("B", true, t); Resume(b); Resume(a);
            Is("A at its write", Saw("A"), "A carried=0");

            // three stacked, any order
            foreach (string order in new[] { "CBA", "ABC", "BAC", "BCA" })
            {
                World("three stacked " + order); sFiles.Remove("C");
                Dictionary<char, Task> k = new Dictionary<char, Task>();
                k['A'] = Start("A", false, m); k['B'] = Start("B", true, t); k['C'] = Start("C", false, g);
                foreach (char x in order) Resume(k[x]);
                Own("A", "A cancels carried=0");
                Own("B", "B carried=0");
                Own("C", "C gone move carried=0");
            }

            Console.WriteLine(sBad == 0 ? "save overlap ok" : "save overlap FAIL " + sBad);
            return sBad == 0 ? 0 : 1;
        }
    }
}
