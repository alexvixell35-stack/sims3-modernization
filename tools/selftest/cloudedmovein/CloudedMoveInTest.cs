// Stubs and cases for mods/ts3fixes/src/CloudedMoveIn.cs, compiled with the shipped file (run.ts). The clock is fake:
// Ts3Fixes.System.Environment shadows System.Environment inside namespace Ts3Fixes, and Simulator.Sleep advances it.
using System;
using System.Collections.Generic;

namespace Sims3.Gameplay.Core { public class Lot { public ulong LotId; public string Name, Address; } }
namespace Sims3.Gameplay
{
    public static class GameStates { public static bool IsWorldShuttingDown; public static string LoadFileName = "MySave"; }
    public interface IMovingModel { }
    public class GameEntryMovingModel : IMovingModel
    {
        public Sims3.Gameplay.Core.Lot mTargetLot;
        public object mTempHousehold = new object();
        public virtual void OnCanceled() { mTempHousehold = null; }
    }
}
namespace Sims3.Gameplay.Utilities { public static class Localization { public static string LocalizeString(string k) { return k; } } }
namespace Sims3.SimIFace
{
    public class ResetException : Exception { }
    public static class Simulator
    {
        public static int Now, Sleeps;
        public static Action OnSleep;
        public static void Sleep(uint t) { Sleeps++; unchecked { Now += 5; } if (OnSleep != null) OnSleep(); if (Sleeps > 100000) throw new Exception("runaway wait"); }
    }
}
namespace Sims3.UI
{
    public static class ProgressDialog
    {
        public static bool Open; public static int Shows;
        public static void Show(string s, bool b) { Open = true; Shows++; }
        public static void Close() { Open = false; }
    }
    public class StyledNotification
    {
        public enum NotificationStyle { kSystemMessage }
        public class Format { public string Text; public Format(string t, NotificationStyle s) { Text = t; } }
        public static List<string> Shown = new List<string>();
        public static void Show(Format f) { Shown.Add((ProgressDialog.Open ? "UNDER-DIALOG " : "") + f.Text); }
    }
}
namespace Ts3Fixes.System
{
    public static class Environment { public static int TickCount { get { return global::Sims3.SimIFace.Simulator.Now; } } }
}

namespace Ts3Fixes
{
    using Sims3.Gameplay;
    using Sims3.Gameplay.Core;
    using Sims3.SimIFace;
    using Sims3.UI;

    // the copy: KeepFrom takes the loaded save's name, op 19 copies it (1 copied, -1 failed)
    static class CloudedSaveGuardCore
    {
        public const string kLoadedNotCopied = "NOT-COPIED";
        public static string TripSave(string loaded, string away) { return loaded ?? ""; }
    }
    static class CloudedIc
    {
        public static int Result, Copies; public static string Named;
        public static int KeepFrom(string s) { Named = s; return 1; }
        public static int Carry(int op, uint a, uint b) { if (op != 19) return -99; Copies++; if (Result == -9) throw new Exception("copy"); return Result; }
    }
    static class SaveRun { sealed class N : global::System.IDisposable { public void Dispose() { } } public static global::System.IDisposable Yield() { return new N(); } }

    public static partial class Fixes
    {
        static bool born, pageThrows, pageFails; static int pageIn;   // the lot comes in on page call number pageIn (0 = never)
        static readonly Dictionary<ulong, int> sCbFails = new Dictionary<ulong, int>();   // CbPageIn's counted refusals
        static readonly List<int> pages = new List<int>(); static readonly List<string> log = new List<string>();
        static bool HlBorn(ulong id) { return born; }
        static void SaveSleep(uint t) { Simulator.Sleep(t); }
        static void HlPage(ulong id, string why) { pages.Add(Simulator.Now); if (pageFails) { int f; sCbFails.TryGetValue(id, out f); sCbFails[id] = f + 1; } if (pageThrows) throw new Exception("page"); if (pages.Count == pageIn) born = false; }
        static void ShortcutLog(string s) { log.Add(s); }
        static readonly List<ulong> sFsAccepted = new List<ulong>(); static readonly List<ulong> marked = new List<ulong>(); static void SgMarkBad(ulong id, bool bad) { if (bad) marked.Add(id); } static readonly List<string> notices = new List<string>(); static int copiesAtApply;
        static int kept; static void FsNotice(string s, bool keep = false) { if (keep) kept++; notices.Add((packed > 0 ? "AFTER-APPLY " : "") + s); }
        static void DiagLine(string s) { }

        // shipped MovingShowHook, spliced in from CloudedBorn.cs by run.ts
        static void CbPageAll(string why, bool a, object b) { }
        static bool MovingShowOrig(IMovingModel model) { var h = model as CmiModelHook; if (h != null) h.ApplyHook(); return true; }   // the dialog: Accept, Apply, result 1
        /*SHOWHOOK*/

        static int packed, paid, moved, fails; static string name;
        public static void FakeApply(CmiModelHook m) { copiesAtApply = CloudedIc.Copies; packed++; paid++; moved++; m.mTempHousehold = null; }   // GameplayMovingModel.Apply

        static void Check(bool ok, string what) { if (!ok) { fails++; Console(name + ": " + what); } }
        static void Console(string s) { global::System.Console.WriteLine("FAIL " + s); }

        static CmiModelHook New(string n, bool clouded, int inOn)
        {
            name = n; born = clouded; pageIn = inOn; pageThrows = false; pageFails = false; sCbFails.Clear(); pages.Clear(); log.Clear(); StyledNotification.Shown.Clear();
            packed = paid = moved = 0; sFsAccepted.Clear(); marked.Clear(); notices.Clear(); kept = 0; CloudedIc.Result = 1; CloudedIc.Copies = 0; CloudedIc.Named = null; copiesAtApply = -1; GameStates.LoadFileName = "MySave"; ProgressDialog.Open = false; ProgressDialog.Shows = 0;
            GameStates.IsWorldShuttingDown = false; Simulator.Sleeps = 0; Simulator.OnSleep = null;
            Simulator.Now = int.MaxValue - 100;   // the tick count wraps during the wait
            var m = new CmiModelHook(); m.mTargetLot = new Lot { LotId = 0xAB, Name = "Goth Manor", Address = "1 Road" };
            return m;
        }
        static int Elapsed() { return unchecked(Simulator.Now - (int.MaxValue - 100)); }
        static void Moved(bool shown) { Check(shown && packed == 1 && paid == 1 && moved == 1 && notices.Count == 0 && CloudedIc.Copies == 0 && !ProgressDialog.Open, "move must go through"); }
        // lot still out: copy, one notice, then EA's Apply, and the next save lets the lot go
        static void LetGo(bool shown, string what)
        {
            Check(shown && packed == 1 && paid == 1 && moved == 1 && !ProgressDialog.Open, "move must go through");
            Check(copiesAtApply == 1 && CloudedIc.Copies == 1 && CloudedIc.Named == "MySave", "copy before Apply");
            Check(notices.Count == 1 && notices[0].StartsWith("The house at Goth Manor could not be loaded") && notices[0].Contains(what), "one notice before Apply");
            Check(kept == 1, "move notice never expires");
            Check(sFsAccepted.Count == 1 && sFsAccepted[0] == 0xAB, "accepted for the next save"); Check(marked.Count == 1 && marked[0] == 0xAB, "source pages marked");
        }
        static void Dropped(bool shown)
        {
            Check(!shown, "Show must be false");
            Check(packed == 0 && paid == 0 && moved == 0, "nothing packed, paid or moved");
            Check(!ProgressDialog.Open, "progress dialog closed");
        }

        public static int Main()
        {
            try { Run(); }
            catch (Exception x) { Console(name + " threw " + x.GetType().Name + " " + x.Message); fails++; }
            global::System.Console.WriteLine(fails == 0 ? "cloudedmovein cases ok" : "cloudedmovein " + fails + " failed");
            return fails == 0 ? 0 : 1;
        }

        static void Run()
        {
            var m = New("not clouded", false, 0); Moved(MovingShowHook(m)); Check(Simulator.Sleeps == 0 && ProgressDialog.Shows == 0, "no wait");
            m = New("in at once", true, 1); Moved(MovingShowHook(m)); Check(Simulator.Sleeps == 0 && ProgressDialog.Shows == 0 && pages.Count == 1, "no wait");
            m = New("in after some steps", true, 5); Moved(MovingShowHook(m));
            Check(pages.Count == 5 && ProgressDialog.Shows == 1, "5 tries behind Processing");
            for (int i = 2; i < pages.Count; i++) Check(unchecked(pages[i] - pages[i - 1]) == 250, "250 ms between tries");
            m = New("in late", true, 70); Moved(MovingShowHook(m)); Check(Elapsed() > 17000, "still waiting near the limit");
            Check(StyledNotification.Shown.Count == 1 && StyledNotification.Shown[0].Contains("The house at Goth Manor is still loading."), "one loading notice");
            m = New("in before the notice", true, 7); Moved(MovingShowHook(m)); Check(StyledNotification.Shown.Count == 0, "no notice under 2 s");

            m = New("never in", true, 0); LetGo(MovingShowHook(m), "MySave.sims3");
            Check(Elapsed() >= 20000 && Elapsed() <= 20100, "goes on at 20 s, got " + Elapsed());
            Check(pages.Count >= 70 && pages.Count <= 81, "one try per 250 ms, got " + pages.Count);
            Check(StyledNotification.Shown.Count == 1, "loading notice once");
            Check(log.Count == 1 && log[0] == "cloudedborn: move goes on lot=0x00000000000000AB (still clouded) copy=1", "log line");
            m = New("copy fails", true, 0); CloudedIc.Result = -1; LetGo(MovingShowHook(m), "NOT-COPIED");
            m = New("no such save", true, 0); CloudedIc.Result = 2; LetGo(MovingShowHook(m), "NOT-COPIED");
            m = New("copy throws", true, 0); CloudedIc.Result = -9; LetGo(MovingShowHook(m), "NOT-COPIED");
            m = New("never saved", true, 0); GameStates.LoadFileName = ""; MovingShowHook(m);
            Check(moved == 1 && CloudedIc.Copies == 0 && notices.Count == 1 && notices[0].Contains("never been saved") && !notices[0].Contains("NOT-COPIED") && !notices[0].Contains("you loaded"), "no save to copy, still goes on");

            // Edit Town merge / split: same wait, same way on
            m = New("edit town, never in", true, 0); m.EditTownHook(); LetGo(true, "MySave.sims3");
            m = New("edit town, in after some tries", true, 3); m.EditTownHook(); Check(moved == 1 && notices.Count == 0, "merge runs");
            m = New("edit town, no target lot", false, 0); m.mTargetLot = null; m.EditTownHook(); Check(moved == 1 && pages.Count == 0, "no lot, EA's Apply");
            m = New("edit town, shutting down", true, 0); Simulator.OnSleep = delegate { GameStates.IsWorldShuttingDown = true; }; m.EditTownHook();
            Check(moved == 0 && m.mTempHousehold == null && notices.Count == 0, "merge dropped");
            // the lot lands from the deferred queue between two tries: seen on the next tick, not the next try
            m = New("in between tries", true, 0); Simulator.OnSleep = delegate { if (Simulator.Sleeps == 60) born = false; };
            Moved(MovingShowHook(m)); Check(Elapsed() == 300 && pages.Count == 2, "seen between tries, got " + Elapsed());
            // a counted refusal that repeats ends the wait; one from before the wait does not count
            m = New("lasting refusal", true, 0); sCbFails[0xAB] = 7; pageFails = true; LetGo(MovingShowHook(m), "MySave.sims3");
            Check(pages.Count == 3 && Elapsed() <= 600, "stops on the second counted refusal in the wait, got " + pages.Count);
            m = New("one counted refusal, then in", true, 4); sCbFails[0xAB] = 7; Simulator.OnSleep = delegate { pageFails = pages.Count == 1; };
            Moved(MovingShowHook(m));

            m = New("no lot name", true, 0); m.mTargetLot.Name = ""; MovingShowHook(m);
            Check(notices.Count == 1 && notices[0].StartsWith("The house at 1 Road ") && StyledNotification.Shown[0].Contains("1 Road"), "address instead");

            // Apply dropped outside a Show (state left behind) must not fail another model's dialog
            m = New("dropped flag is per model", true, 0); GameStates.IsWorldShuttingDown = true; m.ApplyHook();
            Check(CmiShown(true, new object()), "another model stays accepted"); Check(CmiShown(true, m), "flag cleared by the first Show");
            Check(!CmiShown(false, new object()), "cancelled stays cancelled");
            // the same model, moved after a dropped one
            m = New("after a dropped one", true, 0); Simulator.OnSleep = delegate { GameStates.IsWorldShuttingDown = true; }; Dropped(MovingShowHook(m));
            GameStates.IsWorldShuttingDown = false; Simulator.OnSleep = null; born = false; Check(MovingShowHook(m) && moved == 1, "moves");

            m = New("world shutting down", true, 0); Simulator.OnSleep = delegate { if (Simulator.Sleeps == 10) GameStates.IsWorldShuttingDown = true; };
            Dropped(MovingShowHook(m)); Check(Simulator.Sleeps == 10, "stops waiting"); Check(m.mTempHousehold == null, "temp household dropped"); Check(StyledNotification.Shown.Count == 0 && notices.Count == 0 && CloudedIc.Copies == 0, "no notice, no copy");
            m = New("shutting down as the lot comes in", true, 3); Simulator.OnSleep = delegate { if (pages.Count == 2) GameStates.IsWorldShuttingDown = true; };
            born = true; Simulator.OnSleep = delegate { if (Simulator.Sleeps == 8) { born = false; GameStates.IsWorldShuttingDown = true; } };
            Dropped(MovingShowHook(m));

            m = New("no target lot", true, 0); m.mTargetLot = null; Moved(MovingShowHook(m)); Check(pages.Count == 0 && Simulator.Sleeps == 0, "no page-in");
            m = New("page-in throws", true, 0); pageThrows = true; LetGo(MovingShowHook(m), "MySave.sims3");
        }
    }
}
