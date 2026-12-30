// MoveHook and its one second save against model game types (run.ts cuts them out of CloudedTravelHold.cs)
using System;
using Ts3Fixes;
namespace Sims3.SimIFace { public struct ObjectGuid { public static ObjectGuid InvalidObjectGuid; } public class ResetException : Exception { } }
namespace Sims3.UI
{
    public class StyledNotification { public enum NotificationStyle { kSystemMessage } }
    public class Options
    {
        public string SaveName = "Town.sims3";
        public int Saves;
        public bool Result, Refused, Reset;
        public bool SaveGame(bool a, bool b, bool c) { Saves++; if (Reset) throw new Sims3.SimIFace.ResetException(); if (Refused) new SaveRun().MoveBegin(1); return Result; }
    }
    public class Responder { public static Responder Instance = new Responder(); public Options OptionsModel = new Options(); }
}
namespace Sims3.Gameplay.Utilities { public static class Localization { public static string LocalizeString(bool f, string k) { return k; } } }
namespace Sims3.Gameplay.Actors { public class Sim { public bool IsFemale; public void ShowTNSIfSelectable(string s, Sims3.UI.StyledNotification.NotificationStyle n, Sims3.SimIFace.ObjectGuid g) { } } }
namespace Ts3Fixes
{
    public interface IMovingWorldsModel { }
    public static class CloudedCore { public const int kFlagPaged = 1; }
    public static class GameStates { public static bool WorldMoveRequested; public static string LoadFileName; }
    public static class Simulator { public struct Id { public ulong Value; } public static Id CurrentTask = new Id { Value = 1 }; public static int Slept; public static void Sleep(uint n) { if (++Slept == 3) Fixes.Busy = Fixes.Lent = false; } }
    public static partial class Fixes
    {
        public static bool Busy, Lent, sMoved, sSaved;
        public static ulong sSgMoveRedo;
        public static ulong sSgRedone;
        static bool SbBusy() { return Busy; }
        static bool SbLent() { return Lent; }
        public static int Waits;   // SbWait: the shipped one has the ceiling and rethrows ResetException
        static void SbWait(string kind, int t0, bool queued, string asked) { if (kind != CloudedSaveGuardCore.kMove || queued) throw new Exception("SbWait " + kind); if (Busy || Lent) Waits++; Busy = Lent = false; }
        public static bool NoName; public static int Taken = 1;
        public static int Lists;
        static bool CnAny(Predicate<string> match)   // one listing of the saves, lower case and bare
        {
            Lists++;
            if (NoName) throw new InvalidOperationException("list");
            for (int k = 1; k <= Taken; k++) if (match("town - separate" + (k == 1 ? "" : " " + k))) return true;
            return false;
        }
        static bool CnThere(string n) { try { return CnAny(f => f == n.ToLower()); } catch (Exception) { return true; } }
        static void ThLog(string s) { }
        static void SgNotice(string s) { Said.Add(s); }
        public static System.Collections.Generic.List<string> Said = new System.Collections.Generic.List<string>();
    }
    static class MoveTest
    {
        static int sBad;
        // the move always goes; "told" = the notice of an unsaved move
        static void Run(string what, bool saved, bool refusedBefore, bool redoOk, bool redoRefused, bool savedOut, int saves, string name)
        {
            Sims3.UI.Options m = Sims3.UI.Responder.Instance.OptionsModel = new Sims3.UI.Options { Result = redoOk, Refused = redoRefused };
            Fixes.Said.Clear(); Fixes.sMoved = Fixes.sSaved = false; GameStates.WorldMoveRequested = true; Simulator.Slept = 0;
            if (refusedBefore) new SaveRun().MoveBegin(1);
            Fixes.ThHooks.MoveHook(null, null, saved);
            bool ok = Fixes.sMoved && Fixes.sSaved == savedOut && m.Saves == saves && m.SaveName == name && GameStates.WorldMoveRequested && Fixes.sSgMoveRedo == 0
                && Fixes.Said.Contains(CloudedSaveGuardCore.kMoveUnsaved) == !savedOut;
            if (!ok) { Console.WriteLine("FAIL move: " + what + " moved=" + Fixes.sMoved + " saved=" + Fixes.sSaved + " saves=" + m.Saves + " name=" + m.SaveName); sBad++; }
        }
        static int Main()
        {
            Run("saved", true, false, false, false, true, 0, "Town.sims3");
            Run("EA refused, second try writes a new name", false, false, true, false, true, 1, "Town - separate 2.sims3");
            Run("EA refused twice: goes on unsaved", false, false, false, false, false, 1, "Town.sims3");
            Run("second try refused by us: goes on unsaved", false, false, true, true, false, 1, "Town.sims3");
            Run("we refused in SbRun, no separate save: second try writes a new name", false, true, true, false, true, 1, "Town - separate 2.sims3");
            Fixes.sSgRedone = 1;
            Run("the separate save's redo was the one", false, true, true, false, false, 0, "Town.sims3");
            Fixes.sSgRedone = 0; Fixes.NoName = true; Fixes.Lists = 0;
            Run("no free save name: goes on unsaved", false, false, true, false, false, 0, "Town.sims3");
            if (Fixes.Lists != 1) { Console.WriteLine("FAIL move: unreadable list, listings=" + Fixes.Lists); sBad++; }
            Fixes.NoName = false; Fixes.Taken = 150; Fixes.Lists = 0;
            Run("150 names taken: the next one", false, false, true, false, true, 1, "Town - separate 151.sims3");
            if (Fixes.Lists != 1) { Console.WriteLine("FAIL move: 150 names taken, listings=" + Fixes.Lists); sBad++; }
            Fixes.Taken = 1; Fixes.Busy = true;
            Run("another save runs: waits, then saves", false, false, true, false, true, 1, "Town - separate 2.sims3");
            if (Fixes.Waits != 1) { Console.WriteLine("FAIL move: not through SbWait waits=" + Fixes.Waits); sBad++; }
            Fixes.Lent = true;
            Run("SaveName is lent: waits, then saves", false, false, true, false, true, 1, "Town - separate 2.sims3");
            // a quit or load destroys the task inside the second save: nothing goes on into the move
            Sims3.UI.Options o = Sims3.UI.Responder.Instance.OptionsModel = new Sims3.UI.Options { Reset = true };
            Fixes.Lent = false; Fixes.sMoved = false; GameStates.WorldMoveRequested = true;
            bool threw = false;
            try { Fixes.ThHooks.MoveHook(null, null, false); } catch (Sims3.SimIFace.ResetException) { threw = true; }
            if (!threw || Fixes.sMoved || o.SaveName != "Town.sims3" || !GameStates.WorldMoveRequested || Fixes.sSgMoveRedo != 0) { Console.WriteLine("FAIL move: destroyed task threw=" + threw + " moved=" + Fixes.sMoved); sBad++; }
            if (sBad == 0) Console.WriteLine("travelhold town move ok");
            return sBad == 0 ? 0 : 1;
        }
    }
}
