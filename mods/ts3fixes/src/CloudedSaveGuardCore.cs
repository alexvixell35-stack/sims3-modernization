using System;
using System.Collections.Generic;
using System.Globalization;

// node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/CloudedSaveGuardCore.cs --check "node tools/selftest/saveguard/run.ts"
// mutant: ["no scripts: a travel hold waits for them", "!asked && (kind == kGame || Quiet(kind)); }", "!asked && (kind != kMove); }"]
// mutant: ["no scripts: asked again at every save", "return !ignored && !asked && (kind == kGame", "return !ignored && (kind == kGame"]
// mutant: ["no scripts: a background save writes before the question", "!asked && (kind == kGame || Quiet(kind)); }", "!asked && kind == kGame; }"]
// mutant: ["no scripts: a travel save is refused", "return !ignored && !asked && (kind == kGame", "return !asked && (kind == kGame"]
// mutant: ["carried lot counts as out", "return !carried && (", "return ("]
// mutant: ["deferred lot is not out", "(deferred || (rowFlags", "((rowFlags"]
// mutant: ["paged lot is not out", "(rowFlags & CloudedCore.kFlagPaged) != 0 || complete", "complete"]
// mutant: ["born row is not out in complete mode", " != 0 || complete)", " != 0)"]
// mutant: ["equal count is lower", "live < want; }", "live <= want; }"]
// mutant: ["nothing to compare with is lower", "return want > 0 && live", "return live"]
// mutant: ["an object on the live lot is lost", "now.ContainsKey(id) || valid(id)", "valid(id)"]
// mutant: ["an object alive elsewhere is lost", "now.ContainsKey(id) || valid(id)", "now.ContainsKey(id)"]
// mutant: ["a replaced object is lost", "if (made.TryGetValue(cls, out m) && m > 0) { made[cls] = m - 1; continue; }", ""]
// mutant: ["one new object replaces many", "made[cls] = m - 1; ", ""]
// mutant: ["another class replaces", "{ return line.Substring(17); }", "{ return \"\"; }"]
// mutant: ["an old object of the class replaces", " && !src.ContainsKey(id))", ")"]
// mutant: ["what EA removed is lost", "foreach (ulong g in gone) now[g] = true;", ""]
// mutant: ["effect line counts", "line.Substring(0, 16), Num", "line.Substring(2, 14), Num"]
// mutant: ["what left later is lost", "lost.FindAll(before.Contains)", "lost"]
// mutant: ["travel is refused", "isShort && !travel && (", "isShort && ("]
// mutant: ["household or unknown scope is refused at every save", "always && !exempt)", "always)"]
// mutant: ["household or unknown scope is never refused (review F6)", "(!asked || always && !exempt)", "!exempt && (!asked || always)"]
// mutant: ["short lot is written", "return isShort && !travel", "return false && !travel"]
// mutant: ["never refused", "(!asked || always && !exempt)", "always && !exempt"]
// mutant: ["the setting refuses no more than once", "(!asked || always && !exempt)", "!asked"]
// mutant: ["town move looks like a normal save", "if (f.EndsWith(\".MovingWorldUtil.SaveGameForWorldMove\")) return kMove;", ""]
// mutant: ["modal and Passport saves are the player's", "if (f.EndsWith(\".SaveWhenModalExits\")) return kForced;", ""]
// mutant: ["the soak test's saves are the player's", "if (f.Contains(\".AutoSave.\")) return kBackground;", ""]
// mutant: ["town move is refused", "return travel || kind == kMove;", "return travel;"]
// mutant: ["a background save is never refused", "return travel || kind == kMove;", "return travel || kind != kGame;"]
// mutant: ["I/O error is no partial load", "(rc == -20 || rc == -99 || rc == kRcShort)", "(rc == -99 || rc == kRcShort)"]
// mutant: ["fault is no partial load", "(rc == -20 || rc == -99 || rc == kRcShort)", "(rc == -20 || rc == kRcShort)"]
// mutant: ["empty lot is a partial load", "rc == kRcShort) && objects > 0", "rc == kRcShort)"]
// mutant: ["reason without the result", "(rc == 0 ? \"\" : \" rc=\" + rc)", "\"\""]
// mutant: ["deferred lot is said to have a page", "(deferred ? \", only the earlier save holds it\" : \"\")", "\"\""]
// mutant: ["dropped twin counts as lost", "&& Class(p) == Class(l)", "&& false"]
// mutant: ["nothing beside is ever lost", "&& Class(p) == Class(l)", ""]
// mutant: ["an object that was beside is doubled", "foreach (string s in beside) if (Id(s, out id)) old[id] = true;", ""]
// mutant: ["a replacement is doubled", "now.ContainsKey(id) ? m : m + 1", "m"]
// mutant: ["one lost object hides every double", "missing[Class(s)] = m - 1; else", "{ } else"]
// mutant: ["a new object of another class is doubled", "&& missing.TryGetValue(Class(s), out m))", "&& (missing.TryGetValue(Class(s), out m) || true))"]
// mutant: ["a throw after the load leaves the lot as loaded", "!judged && (rc == 0 || rc == -21) ? -99 : rc", "rc"]
// mutant: ["a throw at native's count-differs result stays loaded", "!judged && (rc == 0 || rc == -21)", "!judged && rc == 0"]
// mutant: ["a throw after the verdict takes a whole lot out", "!judged && (rc == 0", "(rc == 0"]
// mutant: ["a later short lot is refused again", "if (any) foreach (ulong id in ids)", "if (false) foreach (ulong id in ids)"]
// mutant: ["only the lot after the asked one is spared", "if (!asked.ContainsKey(id)) asked[id] = 0;", "if (!asked.ContainsKey(id) && id != ids[0]) asked[id] = 0;"]
// mutant: ["nothing asked yet marks all as asked", "bool any = false;", "bool any = true;"]
// mutant: ["refused at every save", "(!asked || always && !exempt)", "true"]
namespace Ts3Fixes
{
    // docs/handoff/save-empty-lot-1212.md: no lot is written while only our page (or the world file / the old save) holds its content.
    // Everything one running save or travel hold keeps over a yield. Saves can overlap (travel, town move, target gone) and resume in
    // any order: each makes its own object at its start and every yield of a save sits between SaveRun.Yield() and Back (SaveSleep), which makes it current
    // again. A new per-save value goes HERE, never in a static (savebarrier/run.ts checks).
    public sealed class SaveRun
    {
        public static SaveRun Cur = new SaveRun();
        // lots paged in by the settle before a save over an old file (SgCopyFirst): that save's own run starts after it
        public static readonly Dictionary<ulong, string> Pre = new Dictionary<ulong, string>();
        public static int Saves;   // saves and holds numbered so far
        // The frame that yields may be a Sim's and get saved: it keeps a number, never the run (waitinglocals). Not found (a loaded
        // save) = nothing to hand back.
        static readonly Dictionary<int, SaveRun> sParked = new Dictionary<int, SaveRun>();
        static int sPark = System.Environment.TickCount;
        public static int Yield() { int slot = ++sPark; sParked[slot] = Cur; return slot; }
        public static void Back(int slot) { SaveRun r; if (sParked.TryGetValue(slot, out r)) { sParked.Remove(slot); Cur = r; } }
        // a travel hold judges the same file as whoever started it, and nothing else of it
        public SaveRun ForHold() { SaveRun r = new SaveRun(); r.sCnName = sCnName; r.sSgName = sSgName; r.TargetGone = TargetGone; return r; }
        // the hold run as current until Back; the caller keeps a number only
        public static int Hold() { int slot = Yield(); Cur = Cur.ForHold(); return slot; }

        public string sCnName;
        public bool sCnCopy;
        public List<ulong> sCnLost = new List<ulong>();
        public bool sCnOver;
        public int sCnNamed;
        public bool sCnAsk;
        public bool sCnSureAsked;
        public bool sCnSure;
        public string sHhbNames = "";
        public bool sHhbCopy;
        public bool sHhbGame;
        public List<ulong> sRpWait = new List<ulong>();
        public string sRpNames = "";
        public bool sCnGo;
        public int sCnGoRes;
        public List<ulong> sCnWarn;
        public List<ulong> sCnLostNow;
        public Dictionary<ulong, string> sSbPagedIn = new Dictionary<ulong, string>();
        public int sSgT0;
        public Dictionary<ulong, List<string>> sSgSaved;
        public int sSgSave;
        public Dictionary<ulong, int> sSgRc = new Dictionary<ulong, int>();
        public Dictionary<ulong, List<string>> sSgBeside = new Dictionary<ulong, List<string>>();
        public bool sSgMove;
        public bool sSgTrip;
        public string sSgName = "";
        public readonly List<ulong> sSgCopyLost = new List<ulong>();   // unproven lots whose copy failed for this write
        public int sSgManifest;
        public bool sCarryRedo;
        public string sLsRefused;   // LostSim.cs
        public List<ulong> sLsWarn;
        public bool sLsGo;
        public object sLsFault;   // a SaveCheckFault; object so this file compiles without LostSimCore.cs
        public bool sDsInSave, sDsShortBusy;   // PetStock.cs, DesimSave.cs
        public string sDsShortLeft = "";
        public readonly List<ulong> sDsShortRefused = new List<ulong>();
        public bool TargetGone, MoveCancels;
        // Town move saves only: true while refused or unfinished. MoveHook runs after SbRun has returned and EA's refusal dialog has let
        // other saves run, so it finds its own save by the task, never by Cur.
        public bool MoveCancel;
        static readonly Dictionary<ulong, SaveRun> sMoves = new Dictionary<ulong, SaveRun>();
        public void MoveBegin(ulong task) { MoveCancel = true; sMoves[task] = this; }
        public static bool MoveTake(ulong task) { SaveRun r; if (!sMoves.TryGetValue(task, out r)) return false; sMoves.Remove(task); return r.MoveCancel; }
        // The separate save (docs/1061), found by its task like a town move: 
        // sSgKeepOld = Save As over a save EA was kept from deleting (SaveExistsHook): this write is always refused
        public bool sSgKeepOld;
        public bool sSgKept;   // SbRun: kept name, written over behind a copy
        public bool sSgMoveFailed;   // a town move's write did not work: the redo's notice is the move's
        // copy-first (CloudedSeparateSave.cs): sSgCopyHeld = no further full copy for this write; sSgNewName = written under a new name, never refused for a lot
        public bool sSgCopyHeld, sSgNewName;
        public bool sSgFresh, sSgTaken;   // the new name must not exist; native found at the write that it did
        public bool sSgArmed;   // the full copy is armed on the write now running: op 13 is its result (stale when not armed)
        public bool sSgCopied;   // a full copy of the old save was made for this save: no further one
        public List<string> sSgSaid = new List<string>();   // what this save told the player; one list for its hook, its write and its retry
        // sSgWrite = the checks are judging a save's write: they refuse nothing, every damaged lot goes to SgKeepWrite's copy lists
        public bool sSgWrite;
        public string sSgSimOut;   // SbNewName: who could not be put back; SaveHook tells it with the new name
        public bool sSgWarned;   // this run's write already told the player a Sim may be missing
        static readonly Dictionary<ulong, SaveRun> sSeps = new Dictionary<ulong, SaveRun>();
        public static void SepBegin(ulong task) { sSeps[task] = new SaveRun(); }
        public void SepJoin(ulong task) { SaveRun r; if (sSeps.TryGetValue(task, out r)) { sSgKeepOld = r.sSgKeepOld; sSgCopyHeld = r.sSgCopyHeld; sSgNewName = r.sSgNewName; sSgFresh = r.sSgFresh; sSgCopied = r.sSgCopied; sSgSaid = r.sSgSaid; sSeps[task] = this; } }
        public static bool SepIn(ulong task) { return sSeps.ContainsKey(task); }
        public static bool SepHas(ulong task) { return sSeps.ContainsKey(task); }
        public static bool SepKeepOld(ulong task) { SaveRun r; return sSeps.TryGetValue(task, out r) && (r.sSgKeepOld = true); }
        public static void SepFresh(ulong task) { SaveRun r; if (sSeps.TryGetValue(task, out r)) r.sSgFresh = true; }
        public static void SepCopy(ulong task, bool held, bool newName, bool copied = false) { SaveRun r; if (sSeps.TryGetValue(task, out r)) { r.sSgCopyHeld = held; r.sSgNewName = newName; r.sSgCopied = copied; } }
        public static void SepSaid(ulong task, List<string> said) { SaveRun r; if (sSeps.TryGetValue(task, out r)) r.sSgSaid = said; }
        public static SaveRun SepTake(ulong task) { SaveRun r; if (sSeps.TryGetValue(task, out r)) sSeps.Remove(task); return r; }
        public static void MoveReset() { sMoves.Clear(); sSeps.Clear(); sParked.Clear(); Cur = new SaveRun(); }   // world quit: a frame torn down without Dispose leaves nothing, no file name reaches another town
    }

    // mutant: ["a kept name is matched as typed only", "return n.EndsWith(\".sims3\") ? n.Substring(0, n.Length - 6) : n;", "return n;"]
    // mutant: ["a kept name is written when its file is there", "if (there(name)) return true;", ""]
    // mutant: ["an unreadable name is written", "if (name.Length == 0) return true;", "if (name.Length == 0) return false;"]
    // mutant: ["a kept name blocks after the player agreed to replace it", "sNames.Remove(Key(name));\n            return false;", "return true;"]
    // mutant: ["the plain save goes on under a kept name", "return string.IsNullOrEmpty(old) || sNames.ContainsKey(Key(old)) ? \"\" : old;", "return saveName;"]
    // mutant: ["the earlier name is put back though it is the kept one", "string.IsNullOrEmpty(old) || sNames.ContainsKey(Key(old))", "string.IsNullOrEmpty(old)"]
    // Passport and the first save in a new town (docs/1061): EA was told that a save of this name is not there, so it neither asked nor
    // deleted. No write to the name while that file exists, until the player agrees to replace it (Agreed); a file that is gone has nothing to lose.
    public static class SepKept
    {
        static readonly Dictionary<string, string> sNames = new Dictionary<string, string>();   // name, SaveName before it
        static string Key(string n)   // as ClearNpc.CnExists compares
        {
            n = n.ToLower();
            if (n.IndexOf(':') >= 0) n = n.Substring(0, n.IndexOf(':'));
            return n.EndsWith(".sims3") ? n.Substring(0, n.Length - 6) : n;
        }
        public static void Keep(string name, string saveName) { sNames[Key(name)] = saveName; }
        public static void Agreed(string name) { if (name != null) sNames.Remove(Key(name)); }
        // name: null = a travel save, writes no named file; "" = unreadable, may be the kept one
        public static bool Refuses(string name, Predicate<string> there)
        {
            if (name == null || sNames.Count == 0) return false;
            if (name.Length == 0) return true;
            if (!sNames.ContainsKey(Key(name))) return false;
            if (there(name)) return true;
            sNames.Remove(Key(name));
            return false;
        }
        // the SaveName to go on with: never a kept name; "" = EA asks for one
        public static string Restore(string saveName)
        {
            string old;
            if (string.IsNullOrEmpty(saveName) || !sNames.TryGetValue(Key(saveName), out old)) return saveName;
            return string.IsNullOrEmpty(old) || sNames.ContainsKey(Key(old)) ? "" : old;
        }
        public static void Reset() { sNames.Clear(); }
    }

    // Pure rules, no game types. A line is RecloudCore.CensusLine: "ID16:class".
    public static class CloudedSaveGuardCore
    {
        // a row of the clouded set whose content would not be in the save; carried = carry-save writes the content itself.
        // complete = kCloudedSaveComplete: plain born rows count too (off: they stay rows of the world file by that mode's design)
        public static bool Out(bool carried, bool deferred, int rowFlags, bool complete)
        {
            return !carried && (deferred || (rowFlags & CloudedCore.kFlagPaged) != 0 || complete);
        }

        // fewer live objects than the page holds (live < 0 = unreadable, counts as fewer); want <= 0 = nothing to compare with
        public static bool Lower(int live, long want) { return want > 0 && live < want; }

        // an effect line ("FX...") has no id: the effect is remade under a new one at every page-in
        public static bool Id(string line, out ulong id)
        {
            id = 0;
            return line.Length > 16 && ulong.TryParse(line.Substring(0, 16), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id);
        }

        static string Class(string line) { return line.Substring(17); }

        // The source lines whose object is lost: not in the lot's vector, alive nowhere else, and not replaced. One object of the same class
        // under an id the source does not know replaces one lost object. gone = ids EA itself removed (tree merge, station reassembly).
        public static List<string> Lost(List<string> source, List<ulong> live, List<string> liveLines, List<ulong> gone, Predicate<ulong> valid)
        {
            Dictionary<ulong, bool> src = new Dictionary<ulong, bool>(), now = new Dictionary<ulong, bool>();
            Dictionary<string, int> made = new Dictionary<string, int>();
            List<string> lost = new List<string>();
            ulong id; int m;
            foreach (string s in source) if (Id(s, out id)) src[id] = true;
            foreach (string s in liveLines)
                if (Id(s, out id) && !src.ContainsKey(id)) { string c = Class(s); made.TryGetValue(c, out m); made[c] = m + 1; }
            foreach (ulong v in live) now[v] = true;
            foreach (ulong g in gone) now[g] = true;
            foreach (string s in source)
            {
                if (!Id(s, out id) || now.ContainsKey(id) || valid(id)) continue;
                string cls = Class(s);
                if (made.TryGetValue(cls, out m) && m > 0) { made[cls] = m - 1; continue; }
                lost.Add(s);
            }
            return lost;
        }

        // a later look at a lot found short: only what was lost then can still be lost; what left the lot since never refuses
        public static List<string> StillLost(List<string> lost, List<string> before) { return before == null ? lost : lost.FindAll(before.Contains); }

        // The kind of a normal save by its call stack ("Type.Method"). EA ignores the result of the town move and of the background saves.
        public const string kForced = "first save", kGame = "save", kMove = "move save", kBackground = "background save", kHold = "travel hold";
        public static string Kind(IEnumerable<string> frames)
        {
            foreach (string f in frames)
            {
                if (f.EndsWith(".MovingWorldUtil.SaveGameForWorldMove")) return kMove;
                if (f.EndsWith(".SaveWhenModalExits")) return kForced;
                if (f.Contains(".AutoSave.")) return kBackground;
            }
            return kGame;
        }

        // EA ignores the result of kForced too (Passport, first save in a new town), but the player started it and is told
        public static bool Told(string kind) { return kind == kGame || kind == kForced; }
        // Rodney 2026-12-27: a save, trip or move always goes through. Refused only where the separate-save hook then writes it under a new name
        // mutant: ["without the separate-save hook a save is refused", "return Separate && (kind", "return (kind"]
        // mutant: ["a trip is refused", "(kind == kGame || Quiet(kind));", "true;"]
        // mutant: ["the travel hold is refused", "return Separate && (kind == kGame || Quiet(kind)); }", "return Separate && (kind != kMove); }"]
        // mutant: ["a background save is never refused", "return Separate && (kind == kGame || Quiet(kind)); }", "return Separate && kind == kGame; }"]
        public static bool RefuseAllowed(string kind) { return Separate && (kind == kGame || Quiet(kind)); }
        public static bool Quiet(string kind) { return kind == kBackground || kind == kForced; }   // never counts as asked

        // Saves that are written whatever is missing. The town move saves before GameStates knows the new town, so it looks like a normal
        // save; refused, EA goes on to the new town ("continue without saving") and everything since the last save is lost, not one lot.
        public static bool Ignored(bool travel, string kind) { return travel || kind == kMove; }
        // CloudedTravelHold.cs stops the move itself after a refusal: then its save is refused like any other
        public static bool MoveCancels { get { return SaveRun.Cur.MoveCancels; } set { SaveRun.Cur.MoveCancels = value; } }
        public static bool Written(bool travel, string kind) { return TargetGone && kind != kHold || Ignored(travel, kind) && (travel || !MoveCancels); }
        // EA deletes the target before save on Save As over a name, a first save over a name and the Passport: a name not listed at the
        // write has nothing left to protect, so no refusal (an unreadable list counts as listed); other saves are not touched
        public static bool TargetGone { get { return SaveRun.Cur.TargetGone; } set { SaveRun.Cur.TargetGone = value; } }
        public const string kLoadedNotCopied = "No extra copy of the save you loaded could be made. Do not delete or overwrite that save: it may be the only one with the house in it.";
        public const string kBusyNotice = "Not saved: another save is still running. Your game and your last save are unchanged. Save again in a moment.";
        // mutant: ["a forced save says the last save is unchanged", "kind == kForced ? text.Replace(kUnchanged, kForcedText) : text", "text"]
        // EA has deleted a file the player agreed to replace before a forced save starts: that text may not say the last save is unchanged
        const string kUnchanged = "Your game and your last save are unchanged.", kForcedText = "Your game is unchanged but not saved yet. If you replaced a save, that file may already be deleted.";
        public static string ForKind(string kind, string text) { return kind == kForced ? text.Replace(kUnchanged, kForcedText) : text; }
        // docs/1061: set once the hook of the separate save is in (CloudedSeparateSave.cs)
        public static bool Separate;
        // not HasTravelData: it is sTravelData != null, true all the time on a travel world (as CbSaveHook)
        public static bool WorldChange(bool travelling, string moving) { return travelling || moving != null; }
        // kGoneLots is true only for a write that goes ahead, and the separate save has its own message
        public static bool GoneTold(bool ignored, bool refused) { return TargetGone && ignored && !refused; }
        // one ".sims3" off: EA adds it only when missing, so this is the name of the file a typed name is written to, also for a doubled one
        // ':' first: LoadFileName is "<name>.sims3:<world>" after a trip home or Edit Town of another world (GameStates.SetLoadFileName).
        // No file name holds a ':', and native rejects one.
        // mutant: ["the world suffix stays in the name", "if (i >= 0) save = save.Substring(0, i);", ""]
        public static string Bare(string save)
        {
            int i = save == null ? -1 : save.IndexOf(':');
            if (i >= 0) save = save.Substring(0, i);
            return save != null && save.EndsWith(".sims3", StringComparison.OrdinalIgnoreCase) ? save.Substring(0, save.Length - 6) : save;
        }
        // the file a save request names: the one place its form is made. null = no name
        // mutant: ["a name without its ending is another file", "Bare(save) + \".sims3\"", "save"]
        public static string File(string save) { return string.IsNullOrEmpty(Bare(save)) ? null : Bare(save) + ".sims3"; }
        // what a separate name is built from: our suffix comes off, so it never stacks; a long name is cut
        // mutant: ["a long name is not cut", "if (b.Length > 40) b = b.Substring(0, 40);", ""]
        public static string SepBase(string save)
        {
            // mutant: ["the suffix stacks", "@\" - separate( [0-9]+)?$\"", "\"$^\""]
            string b = System.Text.RegularExpressions.Regex.Replace(Bare(save) ?? "", @" - separate( [0-9]+)?$", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (b.Length > 40) b = b.Substring(0, 40);
            return b.Trim();
        }
        public delegate bool SepList(Predicate<string> match);   // ClearNpc.CnAny: true when a listed save matches
        // the saves are listed once, not once per name; a listing that throws = no name
        public static string SepNameIn(string save, SepList list)
        {
            var have = new System.Collections.Generic.Dictionary<string, bool>();
            try { list(delegate(string f) { have[f.ToLower()] = true; return false; }); }
            catch (Exception) { return null; }
            // mutant: ["a listed save name is given out again", "have.ContainsKey(n.ToLower())", "false"]
            return SepName(save, n => have.ContainsKey(n.ToLower()));
        }
        // the first free name; null = none, then nothing is written
        public static string SepName(string save, Predicate<string> exists)
        {
            string b = SepBase(save);
            if (b.Length == 0) return null;
            for (int i = 1; i < 10000; i++)
            {
                string n = b + " - separate" + (i == 1 ? "" : " " + i);
                if (!exists(n)) return n;
            }
            return null;
        }
        public static string CopyNotice(string lots) { return "These lots could not be loaded back completely: " + lots + ". A full copy of your save was made first."; }
        public static string RestoredSaveNotice(string lots, bool copy) { return "These lots were restored from an older saved version: " + lots + ". Recent changes on them may be missing." + (copy ? " A full copy of your save was made first." : ""); }
        public static string SimStays(string who) { return who + " could not be put back in the world. Nobody was removed."; }
        public static string CopyNewNameNotice(string lots, string name) { return (lots.Length == 0 ? "" : "These lots could not be loaded back completely: " + lots + ". ") + (OldSplit ? "" : "Your earlier save was not changed. ") + "The game was saved as \"" + name + "\" and you are now playing that save."; }
        public static string SepOutNotice(string lots) { return "Not saved: these lots could not be loaded back: " + lots + ". Your game and your last save are unchanged. Save again to retry."; }
        public static string SepKeptNotice(string name, string lots) { return "The save \"" + name + "\" was not replaced: " + (lots == null ? "the lots could not be checked or another save is running" : "these lots could not be loaded back: " + lots) + ". It was not deleted."; }
        public static string ReplaceFailedNotice(string name) { return "The new save was not written. The save it was to replace is kept in your Saves folder as \"" + name + ".sims3.keep-...\": rename it to \"" + name + ".sims3\" to get it back."; }
        // docs/handoff/save-keep-old-1228.md: native's answer (ClIcCarry op 26): 1 old save in a .keep folder, 2 still in .backup, 3 no copy, 4 split over two folders
        public static string OldSaveNotice(string name, int kept, string folder)
        {
            string safe = "Your earlier save \"" + name + "\" is safe in your Saves folder, in the folder \"";
            return kept == 1 ? safe + folder + "\". If this save failed or the earlier one is not in the load list, remove the ending that starts with \".keep-\" from the folder name (move any other \"" + name + ".sims3\" folder out of the way first)."
                : kept == 2 ? safe + name + ".sims3.backup\". Copy that folder somewhere safe before you save again. To use it, remove the ending \".backup\" from the folder name (move any other \"" + name + ".sims3\" folder out of the way first)."
                : kept == 4 ? "Your earlier save \"" + name + "\" is split over two folders in your Saves folder, \"" + folder + "\" and \"" + name + ".sims3\", because a file of it was in use. Copy both folders somewhere safe before you save again."
                : "No copy of your earlier save \"" + name + "\" could be made, and its folder could not be moved, before it was replaced.";
        }
        public const string kMoveUnsaved = "Your move goes ahead, but the game could not be saved first, so your earlier save does not have what you did since. If that save does not load, use its .backup copy in the Saves folder. Save your game after you arrive.";
        public static string MoveNewNameNotice(string name) { return "For the move, the game was saved as \"" + name + "\" and you are now playing that save. If your earlier save does not load, use its .backup copy in the Saves folder."; }
        public static string MoveSimNotice(string names) { return (names == "?" ? "Some Sims may not be saved completely." : "These Sims could not be saved completely: " + names + ".") + " Your earlier save was not replaced."; }
        public static string kSepFailed { get { return "The separate save could not be written." + (OldSplit ? "" : " Your earlier save was not changed."); } }
        public static bool OldSplit;   // this save left the old one in two folders
        public static string Unchanged(string t) { return OldSplit ? t.Replace(", so it was not changed", "") : t; }
        // a town move whose write failed goes ahead as EA's own "continue without saving": old = the earlier save is there, copy = a full copy of it too
        // mutant: ["a copy that was not made is promised", "(copy ? ", "(true ? "]
        public static string MoveFailedNotice(bool old, bool copy) { return "Not saved: this town could not be written. The move goes ahead. If the disk is still full, your household may not arrive in the new town. "
            + (!old && !copy ? "No earlier save of this name was found to get it back from." : "It is then only in your earlier save" + (old ? ", which is still in your Saves folder" + (copy ? ", and so is its safety copy (its name ends in .keep- and the time)" : "") : "")
            + ". To get it back, load that save. If it is not in the load list, take its newest folder in Saves that ends in .backup or .keep- and the time, and remove that ending from the folder name."); }
        // the write over the old save, after no new name could be written (CloudedSeparateSave.cs)
        // mutant: ["a failed write over is told as saved", "(saved ? \"The game could not be saved under", "(true ? \"The game could not be saved under"]
        public static string OverNotice(string lots, string name, bool saved, bool kept)
        {
            return (lots.Length == 0 ? "" : "These lots could not be loaded back completely: " + lots + ". ")
                + (saved ? "The game could not be saved under a new name, so it was saved as \"" + name + "\"." : "The game could not be saved.")
                + (kept ? " Your previous save is in your Saves folder as " + name + ".sims3.keep- and the date." : "");
        }
        public static string OutNotice(string lots) { return "Not saved: these lots could not be loaded back: " + lots + ". Your game and your last save are unchanged. Save again: if they still cannot load, the game is saved after a safety copy of your old save, and their content may be lost."; }
        public static string LostTripNotice(string lots) { return "Objects are missing from these lots: " + lots + ". The trip or move goes ahead. A safety copy of your save is made first where possible."; }
        public static string NoScriptTripNotice(string lots) { return "These lots loaded without their saved scripts: " + lots + ". The trip or move goes ahead. A safety copy of your save is made first where possible, and their content may be lost."; }
        public static string MoveNotice(string lots) { return "These lots could not be loaded back: " + lots + ". The trip or move goes ahead. A safety copy of your save is made first where possible, and their content may be lost."; }
        public const int kOutCopied = 0, kOutEarlier = 1, kOutNoOld = 2, kOutNone = 3, kOutCopiedLate = 4;   // what OutWritten says about the copy
        public static string OutWritten(string lots, int copy)
        {
            const string file = " (its name ends in .keep- and the time).";
            return "Saved with lots that could not be loaded back: " + lots + ". Their content may be lost in this save. " + (copy == kOutCopied ? "A safety copy of your old save was made first" + file : copy == kOutCopiedLate ? kCopiedLate : copy == kOutEarlier ? "Keep the safety copy made earlier" + file : copy == kOutNoOld ? "There was no old save of this name to copy." : "No safety copy could be made.");
        }
        public const string kEarlierNoCopy = "The last save of this name was written without a safety copy, so the file being copied may already miss content; keep any older copy.";
        public const string kCopiedLate = "A safety copy of the save file was made first. " + kEarlierNoCopy;
        public const string kGoneLots = "Some lots could not be loaded and are saved empty. There was no old file of this save name to keep, so the save was written instead of refused. Your other saves are not changed.";
        public static string GoneSims(string names) { return "Saved without a Sim for " + names + ". There was no old file of this save name to keep, so the save was written instead of refused. Your other saves are not changed."; }

        // a load that failed half way (I/O error, fault) with objects on the lot: a second load would double them
        // shortcut: objects that were there before the load count too; compare with the count before it if such a lot is ever seen blocked
        public static bool Partial(int rc, int objects) { return (rc == -20 || rc == -99 || rc == kRcShort) && objects > 0; }

        // the result of a page-in that threw: one native had loaded is a partial load (as a native fault) unless SgLoaded had judged it
        public static int Thrown(int rc, bool judged) { return !judged && (rc == 0 || rc == -21) ? -99 : rc; }

        // a re-cloud page-in that brought less than its page holds. Native's ClRowEnds keeps the row for it (any rc but 0 / -21)
        public const int kRcShort = -23;
        public const int kRcUnbound = -24;   // native: the objects of a deferred lot are in, a saved script is not (row kept, never loaded again)
        public const int kShortLoads = 4;   // the first load and three retries; a save tries on its own (SgRetry)

        // The line no job may log (queue.ts NEVER_LOG), also when a retry repairs the lot. sinceUs = long.MaxValue: no drop end known
        public static string ShortLine(ulong id, int found, long stored, string lost, int rc, string before, long sinceUs, string why, bool sliced, int load)
        {
            return "recloud: FAIL page-in short lot=0x" + id.ToString("X16") + " found=" + found + " stored=" + stored + " " + lost + " rc=" + rc
                + " after=" + (sinceUs == long.MaxValue || before == null ? "nothing known" : before + " " + sinceUs / 1000 + " ms before") + " why=" + why + " path=" + (sliced ? "sliced" : "one-call") + " load=" + load;
        }
        public static string RepairedLine(ulong id, int found, long stored, int load)
        { return "recloud: short page-in repaired lot=0x" + id.ToString("X16") + " found=" + found + " stored=" + stored + " load=" + load; }
        public static string GaveUpLine(ulong id, int found, long stored, int loads)
        { return "recloud: ERROR short page-in not repaired lot=0x" + id.ToString("X16") + " found=" + found + " stored=" + stored + " loads=" + loads + ": its page is kept, the lot stays short until a save loads the rest"; }

        // why a lot is still out at the write; rc 0 = no page-in got as far as native in this save
        public static string Reason(bool lot, bool household, bool partial, bool deferred, int rc)
        {
            string r = !lot ? "no Lot object" : partial ? "partial load" : household ? "household lot" : rc == -7 ? "objects beside it"
                : rc == -4 || rc == -6 ? "source or page not readable" : rc == 0 ? "page-in not started" : "page-in failed";
            return r + (rc == 0 ? "" : " rc=" + rc) + (deferred ? ", only the earlier save holds it" : "");
        }

        // Objects that stood on the lot before its page loaded beside them and are gone now. page = the page's lines: a line of a class the
        // page has is a dropped twin or a placeholder the page brings itself.
        // shortcut: that also hides a real loss of the same class; native has to report the twins it dropped to tell them apart
        public static List<string> BesideLost(List<string> beside, List<string> page, List<ulong> live, Predicate<ulong> valid)
        {
            List<string> b = beside;
            if (page != null) b = beside.FindAll(l => { ulong id; return Id(l, out id) && !page.Exists(p => Id(p, out id) && Class(p) == Class(l)); });
            return Lost(b, live, new List<string>(), new List<ulong>(), valid);
        }

        // Live objects of the page's classes that neither the page nor the lot had and that replace nothing: doubled
        public static List<string> Doubled(List<string> page, List<string> beside, List<string> live)
        {
            Dictionary<ulong, bool> old = new Dictionary<ulong, bool>(), now = new Dictionary<ulong, bool>();
            Dictionary<string, int> missing = new Dictionary<string, int>();   // class of the page -> its objects that are not live
            List<string> r = new List<string>();
            ulong id; int m;
            foreach (string s in live) if (Id(s, out id)) now[id] = true;
            foreach (string s in beside) if (Id(s, out id)) old[id] = true;
            foreach (string s in page) if (Id(s, out id)) { old[id] = true; missing.TryGetValue(Class(s), out m); missing[Class(s)] = now.ContainsKey(id) ? m : m + 1; }
            foreach (string s in live)
                if (Id(s, out id) && !old.ContainsKey(id) && missing.TryGetValue(Class(s), out m)) { if (m > 0) missing[Class(s)] = m - 1; else r.Add(s); }
            return r;
        }

        // Review F1 (Rodney: warn, make a full copy of the save, then save). What the player reads, in plain words. lots = how many.
        static string Lots(int n) { return n == 1 ? "1 lot" : n + " lots"; }
        const string kCheckUnknown = "One of the mod's save checks failed, so it is not known whether this town saves completely.";
        // docs/1074: may a lot with a damaged page load an older page of it on its own. Keep = only a notice (household, selected Sim,
        // unknown scope, held urns that may be missing from the older page)
        // mutant: ["a household lot is repaired unasked", "household || urnsHeld ?", "urnsHeld ?"]
        public const int kRepairOff = 0, kRepairKeep = 1, kRepairGo = 2, kRepairWait = 3;
        public static int RepairGate(bool on, bool lotKnown, bool household, bool exemptSim, bool urnsHeld)
        {
            if (!on) return kRepairOff;
            // wait = the try is not used up. lotKnown: the lot and the active household are both there; an exempt Sim may only be passing
            // household: also a lot an exempt Sim lives on
            if (!lotKnown) return kRepairWait;
            return household || urnsHeld ? kRepairKeep : exemptSim ? kRepairWait : kRepairGo;
        }
        // temporary refusals (busy, not ready, no world, lot not found, a -7 wait, package not opened): the one try is not used up
        public static bool RepairRetry(int rc) { return rc == -2 || rc == -3 || (rc <= -5 && rc >= -8) || rc == -13 || rc == -30; }
        public const string kRepairTwice = " Some objects may appear twice: check this lot and the lots you changed since.";
        public static string RepairedNotice(string lots) { return "A damaged lot was restored from an older copy: " + lots + ". Recent changes on it may be missing, and things sold, destroyed or taken from it since may be back, some of them twice. The damaged copy is kept."; }
        public static string RepairedShortNotice(string lots) { return "A damaged lot was restored from an older copy, but not everything on it: " + lots + ". Check the lot: things sold, destroyed or taken from it since may also be back, some of them twice. The damaged copy is kept."; }
        public static string RepairFailedNotice(string lots) { return "A damaged lot could not be restored from its older copy: " + lots + ". Its copies are kept."; }
        public static string NoOlderNotice(string lots) { return "This damaged lot has no older copy to restore it from: " + lots + ". Nothing was deleted; the damaged copy is kept."; }
        public static string RepairKeptNotice(string lots) { return "This damaged lot is not restored automatically (it may concern your household): " + lots + ". Nothing was changed; its copies are kept."; }
        // native's older page is in (the newest stayed locked, or was damaged); a repair from an older page has its own notices
        // mutant: ["a repaired lot is also told as older", "&& !repaired", ""]
        public static bool SayOlder(bool pageIn, bool older, bool repaired) { return pageIn && older && !repaired; }
        public static string OlderCopyNotice(string lots) { return "An older copy of this lot was loaded, because the newest one could not be read: " + lots + ". Recent changes on the lot, such as new or moved objects, may be missing. The newer copy is kept."; }

        public const string kCheckThrewAgain = "One of the mod's save checks failed again: this save was not checked. Keep the earlier copy of your save if one was made (its name ends in .keep- and the time).";
        public const string kTripCheckThrew = "One of the mod's save checks failed. The trip or move goes ahead; the save is copied first where possible, unless that was done before.";
        static string Damage(int shortLots, int noScriptLots, int urns, int checks, int restored)
        {
            string s = shortLots > 0 ? Lots(shortLots) + " in this town came back with objects missing or doubled." : "";
            if (restored > 0) s += (s.Length > 0 ? " " : "") + (restored == 1 ? "1 lot in this town was restored from an older saved version: recent changes on it may be missing." : restored + " lots in this town were restored from older saved versions: recent changes on them may be missing.");
            if (noScriptLots > 0) s += (s.Length > 0 ? " " : "") + Lots(noScriptLots) + " in this town " + (noScriptLots == 1 ? "has" : "have") + " objects without their saved scripts.";
            if (urns > 0) s += (s.Length > 0 ? " " : "") + (urns == 1 ? "1 urn or grave" : urns + " urns or graves") + " could not be put into the save: a save made now loses " + (urns == 1 ? "it and its dead Sim." : "them and their dead Sims.");
            if (checks > 0) s += (s.Length > 0 ? " " : "") + kCheckUnknown;
            return s;
        }
        // the arm itself failed (save hooks off, carry throws): no copy can be made, so SaveHook writes under a new name. Trips and town moves never.
        // A refusal changes no save data: no household exemption needed.
        public static bool UnarmedRefuses(bool strict, int armed, string kind) { return strict && armed != 1 && kind != kMove; }
        public static string KeepNotice(int shortLots, int noScriptLots, bool copy, int urns = 0, int checks = 0, int restored = 0)
        {
            return "Saving the town as it is: " + Damage(shortLots, noScriptLots, urns, checks, restored) + (copy
                ? " A full copy of your save is made first, next to it in the Saves folder (the copy's name ends in .keep- and the time); a save name that has no file yet has nothing to copy."
                : " No copy of your save could be made; the game's own .backup of your save holds the save before this one until you save again.");
        }
        public const int kUrnCopied = 1, kUrnNoOld = 2, kUrnNoCopy = -1, kUrnEarlier = 3, kUrnKeptBackup = 4, kUrnNotTried = 5, kUrnNoRoom = 6;
        // after a save written without a grave urn. save = "<name>.sims3"; native names a copy "<save>.keep-<UTC time>"
        public static string UrnNotice(int urns, int copy, string save, bool travel)
        {
            string s = (urns == 1 ? "A grave may be missing in this save: 1 urn or grave" : "Graves may be missing in this save: " + urns + " urns or graves") + " could not be put into it.";
            if (copy == kUrnCopied) return s + " A full copy of the save from before was made in the Saves folder: " + save + ".keep- followed by the time.";
            if (copy == kUrnNoOld) return s + " No copy was made, as " + save + " had no file yet; the save you loaded stays as it was.";
            if (copy == kUrnEarlier) return s + " No new copy was made this time; an earlier " + save + ".keep- copy or your older save stays in the Saves folder.";
            if (copy == kUrnKeptBackup) return s + " No new copy could be made, so the save from before was kept in the Saves folder: " + save + ".keep- followed by the time.";
            if (copy == kUrnNoRoom) return save + " may hold a grave the game no longer has, and it could not be copied first (disk full, or the file is in use). It is left as it is and the game is saved under a new name.";
            return s + (copy == kUrnNotTried ? " No copy of the save was made." : " No copy could be made.") + (travel ? " Keep a copy of " + save + " before you save after the trip." : " The game's own " + save + ".backup holds the save before this one, only until you save again: copy it now to keep it.");
        }
        public static string UnsureNotice(string lots, bool copy)
        {
            return lots + " did not load exactly as stored, and it cannot be told whether anything is missing. " + (copy
                ? "A full copy of your save was made next to it in the Saves folder (the copy's name ends in .keep- and the time)."
                : "No copy of your save could be made: copy your save folder yourself if you want to keep it.");
        }
        public static string UrnGoneNotice(int urns) { return (urns == 1 ? "1 urn or grave that could not be saved was" : urns + " urns or graves that could not be saved were") + " removed from the town."; }
        public const string kKeepFailed = "The full copy of your save could not be made. Your save was written; the game's own .backup of your save holds the save before this one until you save again.";
        // on a trip only the working copy was written: the save file changes at the first save after the trip
        public const string kKeepFailedTrip = "The full copy of your save could not be made. The trip goes on and your save file is not changed yet, but your next save writes over it: copy your save folder yourself before you save again.";
        // A save that needs the full copy is refused when the copy fails (Rodney 2026-12-20 for RecordSkip, docs/370 sec. 57.10; every save since
        // 2026-12-22). strict = native was told to fail the info step itself after a failed copy (res -1). Not a save EA cannot refuse (Written),
        // and not an unarmed copy (the old save may be deleted already: Save As over a name, Passport): those are written and warned (KeepWarned).
        // write 0 = the game did write: an older native ignores strict, or (result 0) another mod displaced our save hook. Never told as refused.
        // A refusal changes no save data: no household exemption needed.
        public static bool KeepRefused(bool strict, int armed, int res, uint write) { return strict && armed == 1 && res == -1 && write != 0; }
        public static bool KeepWarned(int armed, int res, uint write) { return write == 0 && (armed != 1 || res == -1 || res == 0); }
        // EA's name of a save is "<name>.sims3", or "<name>.sims3:<world>" for a world inside it (GameStates.SetLoadFileName).
        // Native checks the name again before it builds a path from it.
        public static string TripSave(string loaded, string travelData)
        {
            foreach (string s in new string[] { loaded, travelData })
            {
                if (s == null) continue;
                int i = s.IndexOf(':');
                string n = i < 0 ? s : s.Substring(0, i);
                if (n.EndsWith(".sims3", StringComparison.OrdinalIgnoreCase)) return n;
            }
            return "";
        }

        // native's answer to a copy (ClIcCarry op 13): 1 copied, 2 no old save of that name (Save As), -1 failed, 0 not reached
        public static string KeepResult(int armed, int res)
        {
            return armed != 1 ? "no copy (save hooks or native not there, arm=" + armed + ")" : res == 1 ? "copied" : res == 2 ? "no old save of that name, the file loaded stays as it was" : res == -1 ? "copy failed" : "not reached";
        }

        // review F4: a lot without its saved scripts (nothing brings them back before the world loads again). Refused only by the player's
        // save that has not asked yet, and by a background save before that question (EA ignores its result); a trip, the travel hold and
        // the town move never wait for it. asked = an earlier player's save was refused for it.
        public static bool NoScriptRefuses(bool ignored, string kind, bool asked) { return !ignored && !asked && (kind == kGame || Quiet(kind)); }

        // record skip (docs/370): one refusal for all its short lots together. Once the player was asked for one of them, every other one found later counts as asked (0 = an earlier save).
        public static void AskedTogether(List<ulong> ids, Dictionary<ulong, int> asked)
        {
            bool any = false;
            foreach (ulong id in ids) if (asked.ContainsKey(id)) any = true;
            if (any) foreach (ulong id in ids) if (!asked.ContainsKey(id)) asked[id] = 0;
        }

        // a travel save (EA ignores the result) only logs. asked = an earlier save was refused for this lot: written now (after a notice and
        // a full copy, SgKeepWrite), unless always (kCloudedSaveRefuseShort). Review F6: a household or unknown-scope lot is checked the same
        // way (exempt means we do not cloud it, not that we do not check it): refused once, then written, also with the test setting, so
        // the household can always save.
        // A lot that is still out has its own rule, whatever the setting: refused once per lot, then copy and write (SgOutRefuse).
        public static bool Refuses(bool isShort, bool travel, bool exempt, bool asked, bool always) { return isShort && !travel && (!asked || always && !exempt); }
    }
}
