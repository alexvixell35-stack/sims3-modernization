// Model world for tools/selftest/cslreader/run.ts: the native defer rows, the load's reader and EA's EndLoadObjects body.
using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    static class LoadSaveManager { public static ulong GetCurrentGameGuid() { return 7; } }
    static class SimClock { public static long CurrentTicks = 9; }

    static class CloudedIc
    {
        public static int V = 19;
        public static List<ulong> Rows = new List<ulong>(), Refuse = new List<ulong>();   // Refuse: load-now cannot read them
        public static Dictionary<ulong, uint> On = new Dictionary<ulong, uint>();         // saved objects on the lot now
        public static bool Match = true, LoadThrows;
        public static uint All = 2;   // objects the list names per lot (~0 = no complete id line)
        public static int Count() { return Rows.Count; }
        public static ulong Id(int i) { return Rows[i]; }
        public static int Version() { return V; }
        static ulong U(uint lo, uint hi) { return lo | (ulong)hi << 32; }
        public static uint DeferRow(uint lo, uint hi, int what)
        {
            if (!Rows.Contains(U(lo, hi)) && !On.ContainsKey(U(lo, hi))) return uint.MaxValue;   // native asks the list, which also names lots that are in
            uint on; On.TryGetValue(U(lo, hi), out on);
            if (what == 5) return V < 19 ? 0xC1A55u : All;
            return what == 4 ? (V < 17 ? 0xC1A55u : on) : what == 0 && All == 0 ? 0u : 2;   // an older native answers its census word for an unknown question
        }
        public static void Done(uint lo, uint hi, int rc, int why) { if (rc == 0) Rows.Remove(U(lo, hi)); }
        public static int DeferMatch(uint a, uint b, uint c, uint d) { Fixes.How.Add("match"); return Match ? 1 : 0; }
        public static int DeferLoadNow()
        {
            Fixes.How.Add("loadnow");
            if (LoadThrows) throw new InvalidOperationException();
            Rows.RemoveAll(id => !Refuse.Contains(id));
            return Rows.Count;
        }
    }

    public static partial class Fixes
    {
        public static readonly List<string> How = new List<string>(), Diag = new List<string>();
        static object sCslReader;
        static bool HoldFails, HoldThrows, Off, BookThrows, ShortThrows;
        static readonly List<ulong> Judged = new List<ulong>();   // lots load-now asks the guard about
        static void SgRowShort(ulong id) { Judged.Add(id); if (ShortThrows) throw new InvalidOperationException(); }
        static readonly Dictionary<ulong, int> sCbEnsureHeld = new Dictionary<ulong, int>(), sCbFails = new Dictionary<ulong, int>(), sCbSettle = new Dictionary<ulong, int>(), sCbBackoff = new Dictionary<ulong, int>();
        static readonly Dictionary<ulong, int> sSgPartial = new Dictionary<ulong, int>();
        static readonly Dictionary<ulong, string> sSgNoScript = new Dictionary<ulong, string>();
        static void SgNoScript(ulong id, string why) { sSgNoScript[id] = why; }
        static readonly int[] sC = new int[10000];
        static int[] PatchCounters() { return sC; }
        static uint Lo(ulong v) { return (uint)v; }
        static uint Hi(ulong v) { return (uint)(v >> 32); }
        static void ShortcutLog(string l) { }
        static void DiagLine(string l) { Diag.Add(l); }
        static bool ShortcutOn(string s) { return !Off; }
        static bool CslDeferred(ulong id) { return CloudedIc.Rows.Contains(id); }
        static int CslDeferCount() { return CloudedIc.Rows.Count; }
        static void SpiCancel(ulong id) { How.Add("cancel"); }
        static void SgPagedIn(ulong id) { if (BookThrows) throw new InvalidOperationException(); How.Add("pagedin"); }
        static void SgThrew(ulong id, string w, Exception x) { How.Add("threw"); }
        static bool CslHold() { How.Add("hold"); if (HoldThrows) { HoldThrows = false; throw new InvalidOperationException(); } if (HoldFails) return false; sCslReader = new object(); return true; }
        static void EndLoadOrig() { How.Add("ea"); sCslReader = null; }   // EA's body: post-loads, then the reader is disposed

        static int sBad, sRun;
        static void Ok(bool ok, string what) { sRun++; if (!ok) { sBad++; Console.WriteLine("FAIL " + what + " [" + string.Join(",", How.ToArray()) + "]"); } }
        static bool Said(string s) { return Diag.Exists(l => l.Contains(s)); }
        static void World(params ulong[] rows)
        {
            CloudedIc.V = 19; CloudedIc.All = 2; sSgPartial.Clear(); sSgNoScript.Clear(); CloudedIc.Rows.Clear(); CloudedIc.Rows.AddRange(rows); CloudedIc.Refuse.Clear(); CloudedIc.On.Clear(); CloudedIc.Match = true; CloudedIc.LoadThrows = false;
            How.Clear(); Diag.Clear(); sCslReader = null; HoldFails = HoldThrows = Off = BookThrows = ShortThrows = false; Judged.Clear();
            sCslNoReader.Clear(); sCbEnsureHeld.Clear(); sCbFails.Clear();
        }
        static string EndLoad() { EndLoadHook(); return string.Join(",", How.ToArray()); }

        static int Main()
        {
            const ulong A = 0x6C11001C10891B60, B = 0x0908001F82494770;
            // EndLoadObjects
            World(); Ok(EndLoad() == "ea", "nothing deferred: EA's load");
            World(A, B); Ok(EndLoad() == "match,hold" && sCslReader != null && CslDeferred(A), "the same game: lots wait, the reader is held");
            How.Clear(); Ok(EndLoad() == "ea", "a hold exists: no second load-now");
            World(A, B); CloudedIc.Match = false; Ok(EndLoad() == "match,loadnow,ea" && CslDeferCount() == 0, "another game: every lot in, then EA's body");
            Ok(Judged.Count == 2 && Judged.Contains(A) && Judged.Contains(B), "load-now: every lot it loaded is judged by its saved ids");
            World(A, B); CloudedIc.Match = false; CloudedIc.Refuse.Add(B); EndLoad(); Ok(Judged.Count == 1 && Judged[0] == A, "load-now: a lot that is still out is not judged");
            World(A, B); CloudedIc.Match = false; ShortThrows = true; Ok(EndLoad() == "match,loadnow,threw,threw,ea" && Judged.Count == 2, "load-now: a throw in one verdict does not stop the next lot or EA's load");
            World(A, B); Ok(EndLoad() == "match,hold" && Judged.Count == 0, "no load-now: nothing to judge");
            World(A, B); Off = true; Ok(EndLoad() == "loadnow,ea" && CslDeferCount() == 0, "switch off: every lot in");
            World(A, B); CloudedIc.Match = false; CloudedIc.Refuse.Add(B);
            Ok(EndLoad() == "match,loadnow,hold" && sCslReader != null && CslDeferred(B) && !CslDeferred(A) && sSgNoScript.Count == 0 && Said("load-now left 1 deferred lots with the reader held"), "a refused lot keeps the reader, EA does not dispose it");
            World(A); CloudedIc.Match = false; CloudedIc.Refuse.Add(A); HoldFails = true;
            Ok(EndLoad() == "match,loadnow,hold,ea" && Said("ERROR load-now left 1 deferred lots without a reader"), "refused and no hold: named, EA's body runs");
            World(A); HoldFails = true; Ok(EndLoad() == "match,hold,loadnow,ea" && CslDeferCount() == 0, "hold refused: every lot in");
            World(A); HoldThrows = true; Ok(EndLoad() == "match,hold,loadnow,ea", "the hold threw: every lot in");
            World(A); HoldThrows = true; CloudedIc.Refuse.Add(A); Ok(EndLoad() == "match,hold,loadnow,hold" && sCslReader != null, "the hold threw, a lot refused: held at the second try");
            World(A); CloudedIc.Match = false; CloudedIc.LoadThrows = true; Ok(EndLoad() == "match,loadnow,loadnow,ea", "load-now threw twice: EA's body still runs");

            World(A, B); CloudedIc.Match = false; CloudedIc.Refuse.Add(A); CloudedIc.Refuse.Add(B); CloudedIc.On[B] = 1;
            Ok(EndLoad() == "match,loadnow,hold" && !sSgNoScript.ContainsKey(A) && sSgNoScript.ContainsKey(B), "load-now left objects without scripts on B: out, never a second copy; A is empty and loads later");
            World(A); CloudedIc.V = 16; CloudedIc.Match = false; CloudedIc.Refuse.Add(A); EndLoad(); Ok(sSgNoScript.Count == 0, "an older native is not asked what stands on the lot");
            World(A); CloudedIc.Match = false; CloudedIc.Refuse.Add(A); CloudedIc.On[A] = uint.MaxValue; EndLoad(); Ok(sSgNoScript.Count == 0, "a lot the list does not name: no verdict");

            // a page-in of a row without its reader
            World(A); sCslReader = new object(); CloudedIc.On[A] = 2; Ok(!CslKeepLoaded(A, "t") && CslDeferred(A), "the reader is there: normal page-in");
            World(A); Ok(!CslKeepLoaded(A, "t") && CslDeferred(A) && How.Count == 0 && sSgPartial.Count == 0, "empty lot: it loads, that is its first copy");
            World(B); CloudedIc.On[A] = 2; Ok(!CslKeepLoaded(A, "t") && How.Count == 0 && sCslNoReader.Count == 0, "not a deferred row: normal page-in");
            World(A, B); CloudedIc.On[A] = 2; sCbFails[A] = 1;
            Ok(CslKeepLoaded(A, "t") && !CslDeferred(A) && CslDeferred(B) && sCslNoReader[A] == 2 && sCbEnsureHeld[A] == CloudedCore.kEnsureUnbound && sCbFails.Count == 0, "saved objects in: row ended, lot marked, no load");
            Ok(Said("ERROR lot kept as loaded, no reader left lot=0x" + A.ToString("X16") + " why=t saved objects on it 2") && string.Join(",", How.ToArray()) == "cancel,pagedin", "named and booked once");
            World(A); CloudedIc.On[A] = 1; Ok(!CslKeepLoaded(A, "t") && CslDeferred(A) && sSgPartial[A] == 1 && sCslNoReader.Count == 0 && Said("ERROR lot half loaded, no reader left") && Said("saved objects on it 1 of 2"), "a part of them: the row stays, the lot counts as out");
            sSgPartial[A] = 3; Diag.Clear(); Ok(!CslKeepLoaded(A, "t") && sSgPartial[A] == 3 && Diag.Count == 0, "still a part: the loads counted so far stay, no second line");
            CloudedIc.On[A] = 2; Ok(CslKeepLoaded(A, "t") && sSgNoScript.ContainsKey(A), "the rest came later, without a reader: in, but no save writes it");
            World(A); CloudedIc.On[A] = 2; Ok(CslKeepLoaded(A, "t") && sSgNoScript.ContainsKey(A), "all in at once, no reader: no save writes it");
            foreach (int rc in new int[] { -20, -22 }) { World(A); CloudedIc.On[A] = 2; CslBlindIn(A, true, rc); Ok(CslDeferred(A) && CslKeepLoaded(A, "t") && sSgNoScript.ContainsKey(A), "blind page-in rc=" + rc + " brought every object: kept, no save writes it"); }
            World(A); CloudedIc.V = 17; CloudedIc.On[A] = 2; Ok(!CslKeepLoaded(A, "t") && CslDeferred(A) && sSgPartial.ContainsKey(A) && Said("saved objects on it 2 of ?"), "a native before 19 does not know the count: out");
            World(A); CloudedIc.All = uint.MaxValue; CloudedIc.On[A] = 2; Ok(!CslKeepLoaded(A, "t") && CslDeferred(A) && sSgPartial.ContainsKey(A), "no complete id line: out");
            foreach (int rc in new int[] { 0, -21 }) { World(A); CslBlindIn(A, true, rc); Ok(sSgNoScript.ContainsKey(A) && sCslNoReader.ContainsKey(A), "paged in blind rc=" + rc + ": counts as out, stays loaded"); }
            World(A); CslBlindIn(A, true, -4); Ok(sSgNoScript.Count == 0 && sCslNoReader.Count == 0, "blind and refused: the row says it is out");
            World(A); CslBlindIn(A, false, 0); Ok(sSgNoScript.Count == 0 && sCslNoReader.Count == 0, "with its reader: a normal lot");
            World(A); CloudedIc.All = 0; CslBlindIn(A, true, 0); Ok(sSgNoScript.Count == 0, "a lot saved empty loses nothing");
            World(A); CloudedIc.On[A] = 2; BookThrows = true; Ok(CslKeepLoaded(A, "t") && !CslDeferred(A) && How.Contains("threw"), "a throw in the books never loads it again");
            World(A); CloudedIc.V = 16; Ok(!CslKeepLoaded(A, "t") && CslDeferred(A) && sSgPartial.Count == 0, "an older native: the old path, its census word is no object count");
            if (sBad == 0) Console.WriteLine("cslreader " + sRun + "/" + sRun + " ok");
            return sBad == 0 ? 0 : 1;
        }
    }
}
