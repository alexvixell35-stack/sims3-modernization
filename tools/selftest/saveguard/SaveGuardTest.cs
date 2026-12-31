// Runs the real CloudedSaveGuard.cs and CloudedSaveGuardCore.cs on a model world; everything else of Fixes is a stub.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Sims3.SimIFace
{
    public class ResetException : System.Exception {}
    public struct ObjectGuid { public ulong Value; public ObjectGuid(ulong v) { Value = v; } }
    public static class Simulator { public static ObjectGuid CurrentTask = new ObjectGuid(5); public static System.Action OnSleep; public static void Sleep(uint n) { if (OnSleep != null) OnSleep(); } public static void DestroyObject(ObjectGuid g) { Ts3Fixes.Fixes.Gone(g.Value); } }
    public static class Objects { public static bool IsValid(ObjectGuid g) { if (Ts3Fixes.Fixes.IdsThrow) throw new InvalidOperationException(); return Ts3Fixes.Fixes.Alive.ContainsKey(g.Value); } }
}
namespace Sims3.Gameplay.Abstracts
{
    public class GameObject
    {
        public bool HasBeenDestroyed;
        public static T GetObject<T>(ObjectGuid g) where T : GameObject { GameObject o; Ts3Fixes.Fixes.Kept.TryGetValue(g.Value, out o); return o as T; }
    }
}
namespace Sims3.Gameplay.Objects.Decorations.Mimics { public class MovieSetPiece : GameObject { } public class Other : GameObject { } }
namespace Sims3.Gameplay
{
    public class TripData { public string mSaveName; }
    public static class GameStates { public static bool WorldMoveRequested; public static string LoadFileName = "Town.sims3"; public static TripData sTravelDataSet { set { sTravelData = value; } } static TripData sTravelData; public static bool IsTravelling; public static string MovingWorldName; }
}

namespace Sims3.Gameplay.CAS { }
namespace Sims3.Gameplay.Core
{
    public class Lot { public ulong LotId; }
    public static class LotManager { public static List<Lot> AllLots = new List<Lot>(); public static ulong Restored, Kept; public static ulong None; public static Lot GetLot(ulong id) { return id == None ? null : new Lot { LotId = id }; } }
}

namespace Ts3Fixes
{
    static class Instantiator { public static bool kCloudedSaveRefuseShort, kCloudedSavePageInFirst, kCloudedNoEmptyLot, kCloudedSaveComplete, kCloudedLotRepair = true; }

    public class Household { public static Household ActiveHousehold; }
    static class CloudedIc
    {
        public static int Cur = -3, Older = 4, Any = -4, Used, Doubt;   // op 26: the current page's state, the older page's answer, switches asked
        public static int OlderIn; public static int Mark(int op, uint lo, uint hi, uint ask, uint use, uint w, uint f) { if (op == 31) return OlderIn; if (op != 26) return -1; if (ask == 0) return Cur; if (ask == 4) return Doubt; if (use != 0) Used++; return use == 2 && Older == -4 ? Any : Older; }
        public static bool CountThrows; public static int Count() { if (CountThrows) throw new InvalidOperationException("count"); return Fixes.Rows.Count; }
        public static int FromOk = 1; public static string From;   // the save named for a travel save's copy
        public static bool FromThrows; public static int KeepFrom(string s) { if (FromThrows) throw new InvalidOperationException("from"); From = s; return FromOk; }
        public static int Refusals;   // op 14: -1 = a native without the strict arm
        public static int Armed = 1, KeepRes = 1;   // native's answers to the full copy: op 12 (armed), op 13 (result)
        public static int Disarmed;   // op 13 id 1
        public static uint Strict;   // lo of the last arm (1 = a failed copy refuses)
        public static List<string> Marks = new List<string>(); public static int Copies, CopyNow = -1, Asides, AsideNow = -1;   // ops 19-21, 25
        public static int Kept; public static int Backstop;   // op 28: what native's backstop did (3 = set aside, -2 = not written)
        public static string CopiedFrom; public static int Behind, NoFilter, UrnKeep = 1; public static bool OldNative; public static List<int> Urn = new List<int>(); public static int Carry(int op, uint lo, uint hi) { if (OldNative && op >= 33 && op <= 35) return -1; if (Disk.On && (op == 12 || op == 13 || op == 19 || (op >= 33 && op <= 35))) return Disk.Carry(From, op, lo, hi); if (op == 31) return Behind; if (op == 33 || op == 34 || op == 35) { Urn.Add(op); return op == 33 ? 1 : UrnKeep; } if (op == 30 && NoFilter == 1 && lo == Sims3.Gameplay.Core.LotManager.Restored) return 4; if (op == 30) return lo == Sims3.Gameplay.Core.LotManager.Restored ? 1 : lo == Sims3.Gameplay.Core.LotManager.Kept ? 2 : 0; if (op == 20 || op == 21) { Marks.Add((op == 20 ? "+" : "-") + lo); return 1; } if (op == 25) { Asides++; return AsideNow; } if (op == 19) { Copies++; CopiedFrom = From; return CopyNow; } if (op == 28) { int b = Backstop; Backstop = 0; return b; } if (op == 26) { int k = Kept; if (lo == 0 || k == lo) Kept = 0; return lo == 0 ? k : 0; } if (op != 14) Fixes.Order.Add("carry" + op); if (op == 12) Strict = lo; if (op == 13 && lo == 1) { Disarmed++; return 0; } return op == 12 ? Armed : op == 13 ? KeepRes : op == 14 ? Refusals : op == 15 ? ListArm(lo) : op == 16 ? ListRes : -1; }
        public static class Disk
        {
            public static bool On, NoCopy, NoRename, Displaced;
            public static Dictionary<string, List<ulong>> Files; public static List<List<ulong>> Keeps = new List<List<ulong>>();
            static Dictionary<string, int> sVer; static Dictionary<string, KeyValuePair<int, List<ulong>>> sNote;   // version 0 = hold
            static List<ulong> sMiss = new List<ulong>(); static bool sArmed, sStrict; static string sArmName; static int sRes;
            public static void New(params ulong[] graves)
            {
                On = true; NoCopy = NoRename = Displaced = sArmed = false; Keeps.Clear(); sMiss.Clear();
                Files = new Dictionary<string, List<ulong>>(StringComparer.OrdinalIgnoreCase); sVer = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                sNote = new Dictionary<string, KeyValuePair<int, List<ulong>>>(StringComparer.OrdinalIgnoreCase);
                Put("town.sims3", graves);
            }
            static void Put(string n, IEnumerable<ulong> graves) { Files[n] = new List<ulong>(graves); int v; sVer.TryGetValue(n, out v); sVer[n] = v + 1; }
            static void Note(string n, int ver) { sNote[n] = new KeyValuePair<int, List<ulong>>(ver, new List<ulong>(sMiss)); }
            static int Copy(string n) { if (!Files.ContainsKey(n)) return 2; if (NoCopy) return -1; Keeps.Add(new List<ulong>(Files[n])); return 1; }
            public static int Carry(string n, int op, uint lo, uint hi)
            {
                if (op == 12) { sArmed = true; sStrict = lo == 1; sArmName = n; sRes = 0; return 1; }
                if (op == 13) { if (lo == 1) { sArmed = false; return 0; } return sRes; }
                if (op == 19) return Copy(n);
                if (op == 33) { ulong id = lo | (ulong)hi << 32; if (id == 0) sMiss.Clear(); else sMiss.Add(id); return 1; }
                if (op == 35) { if (sMiss.Count == 0) sNote.Remove(n); else Note(n, sVer[n]); return 1; }
                if (!Files.ContainsKey(n)) { sNote.Remove(n); return 3; }
                KeyValuePair<int, List<ulong>> note; bool there = sNote.TryGetValue(n, out note);
                if (!there || note.Key != 0)
                {
                    if (sMiss.Count == 0) return 0;
                    if (there && note.Key == sVer[n] && sMiss.TrueForAll(note.Value.Contains)) return 0;
                }
                if (lo == 2) { Note(n, 0); return 0; }
                int r = Copy(n);
                if (lo == 1 && r == -1 && !NoRename) { Keeps.Add(Files[n]); Files.Remove(n); return 2; }
                if (r == -1) Note(n, 0); else Note(n, sVer[n]);
                return r;
            }
            // EA's write with the save hook in it: the armed copy first, a strict failed copy writes nothing
            public static uint Write(string n, List<ulong> graves)
            {
                if (sArmed && !Displaced) { sArmed = false; sRes = Copy(sArmName); if (sRes == -1 && sStrict) return 7; }
                Put(n, graves); return 0;
            }
            public static void Add(string n, params ulong[] g) { Put(n, g); }
            public static bool Kept(ulong id) { return Keeps.Exists(k => k.Contains(id)); }
            public static bool Has(ulong id) { foreach (List<ulong> f in Files.Values) if (f.Contains(id)) return true; return Keeps.Exists(k => k.Contains(id)); }
        }
        public static int ListArmed = 1, ListRes = 1; public static uint ListStrict;   // the list of clouded lots: op 15 (armed), op 16 (result)
        static int ListArm(uint lo) { ListStrict = lo; return ListArmed; }
        public static bool Skip; public static int Reserve(int op, uint lo, uint hi) { return op == 15 && Skip ? 1 : 0; }
        public static int LotCount(uint lo, uint hi) { if (Fixes.LineThrows) throw new InvalidOperationException(); return Fixes.OnLot; }
        public static ulong Id(int i) { return Fixes.Rows[i]; }
        public static uint All, OnSaved, DefN; public static int V;   // the save's id list of a deferred lot: objects it names, of them on the lot now (~0 = not known), the row's count
        public static int Version() { return V; }
        public static uint DeferRow(uint lo, uint hi, int what) { return what == 5 ? All : what == 4 ? OnSaved : what == 0 ? DefN : what == 1 ? 1 : uint.MaxValue; }
        public static int PagedState(uint lo, uint hi) { return Fixes.Paged.Contains(((ulong)hi << 32) | lo) ? (int)CloudedCore.kFlagPaged : 0; }
    }

    public static partial class Fixes
    {
        static bool CbListSaveFailed(int res) { return false; }   // cloudedlistowed covers it
        // ---- the model ----
        public static Dictionary<ulong, bool> Alive = new Dictionary<ulong, bool>();
        public static Dictionary<ulong, GameObject> Kept = new Dictionary<ulong, GameObject>();
        public static List<ulong> Rows = new List<ulong>(), Paged = new List<ulong>();
        static List<string> Live = new List<string>(), Log = new List<string>(), How = new List<string>();
        static List<ulong> Def = new List<ulong>(), Merged = new List<ulong>(), Drop = new List<ulong>(), Exempt = new List<ulong>();
        public static int OnLot; public static bool IdsThrow, LineThrows;
        public static void Gone(ulong id) { Alive.Remove(id); Live.RemoveAll(s => s.StartsWith(id.ToString("X16"))); }
        static Dictionary<ulong, bool> sCbHhBorn = new Dictionary<ulong, bool>();
        static bool Complete, On, Throws, StationNull; static int PageInAfter, Count; static bool ResetPage, ResetLast;

        // ---- stubs ----
        class CbCheck { public int Rc, RowLost, RowExtra; public ulong Id; public long N; public uint C, Flags; public string Why = "test"; public bool Defer, Older; public int Unbound; public long Step; }
        static Dictionary<ulong, long> sCbBackoff = new Dictionary<ulong, long>();
        static bool CbBackedOff(ulong id) { long t; return sCbBackoff.TryGetValue(id, out t) && CbNowUs() < t; }
        static Dictionary<ulong, string> sRcDropEnd = new Dictionary<ulong, string>();
        static long RcSinceFlushUs(ulong id) { return sRcDropEnd.ContainsKey(id) ? 7000 : long.MaxValue; }
        class CbLotState { public int Count; public uint Census; }
        class RcLot { public List<string> Census; }
        static bool sSaveBarrier, sCarryRedo;
        // model stand-ins for the lot in flight (CloudedSliced.cs / CloudedRecloud.cs are not compiled here)
        class RcSlice { public ulong Id; }
        static ulong sSpiFlight, sCbNow; static RcSlice sRcSlice; static string SgLotNames(List<ulong> ids) { return "L" + ids.Count; } public static bool Late; static bool SbLate() { return Late; }
        static int AliveN; static void SbAlive() { AliveN++; }
        static bool SbListLost(string tell = null) { return false; }   // the queue is off here; the listing is SepSaveTest's
        static Dictionary<ulong, bool> sCarry = new Dictionary<ulong, bool>();
        static List<CbCheck> sCbChecks = new List<CbCheck>();
        static Dictionary<ulong, RcLot> sRcLots = new Dictionary<ulong, RcLot>();
        static Dictionary<ulong, List<ulong>> sCbMarkIds = new Dictionary<ulong, List<ulong>>();
        static Dictionary<ulong, List<string>> sCbMarkClasses = new Dictionary<ulong, List<string>>();
        static Dictionary<ulong, List<ObjectGuid>> sCbKept = new Dictionary<ulong, List<ObjectGuid>>();
        static Dictionary<ulong, bool> Sail;
        static int[] sC = new int[10000];
        static int[] PatchCounters() { return sC; }
        static uint Lo(ulong v) { return (uint)v; }
        static uint Hi(ulong v) { return (uint)(v >> 32); }
        static void ShortcutLog(string l) { Log.Add(l); }
        static List<string> Diag = new List<string>();
        static uint Classes = 1;   // census of the lot now, K() has 1
        static void DiagLine(string l) { Diag.Add(l); }
        static int Ens, EnsNs; static long sCbStep;   // the lot's ensure state at a replay
        static bool EnsReset; static int CbEnsureState(Lot lot, ulong id, out int ns) { if (EnsReset) throw new Sims3.SimIFace.ResetException(); ns = EnsNs; return Ens; }
        // a check whose replay ran at the ceiling (60 steps) with two objects still without scripts
        static CbCheck Ceil(ulong id, long n) { CbCheck c = K(id, n); Rows.Add(id); sCbChecks.Add(c); Ens = CloudedCore.kEnsureUnbound; EnsNs = 2; sCbStep = 60; Count = (int)n - 1; SgReplayUnbound(null, id); return c; }
        static void Ceilings(List<string> src)
        {
            List<string> shorter = Ls(L(1, "A"), L(2, "B"));
            int copyWas = CloudedIc.CopyNow; string nameWas = sSgName;
            Reset(); CloudedIc.Marks.Clear(); CbCheck c = Ceil(10, 3);
            Ok(c.Unbound == 2 && string.Join(",", CloudedIc.Marks.ToArray()) == "+10" && Logged("replay before ready lot=0x000000000000000A unbound=2 steps=60"), "ceiling: marked and logged at the replay");
            Live = shorter; SgJudge(c, src, null, 0); SgCeilingLate(10);
            Ok(sSgShort.Count == 1 && !CloudedIc.Marks.Contains("-10"), "ceiling: stays short, stays marked");
            Live = src; SgCeilingLate(10);
            Ok(sSgShort.Count == 0 && CloudedIc.Marks.Contains("-10"), "ceiling: complete later, the mark goes");
            Reset(); CloudedIc.Marks.Clear(); c = Ceil(10, 3); Live = shorter; SgJudge(c, src, null, 0); sCbChecks.Clear(); Live = src;
            Ok(!SgRefuse(false, "save") && sSgShort.Count == 0 && CloudedIc.Marks.Contains("-10"), "ceiling: whole at the save, the mark goes");
            Reset(); CloudedIc.Marks.Clear(); Rows.Add(10); sCbChecks.Add(K(10, 3)); Ens = CloudedCore.kEnsureReady; SgReplayUnbound(null, 10);
            Ok(sCbChecks[0].Unbound == 0 && CloudedIc.Marks.Count == 0, "ceiling: a ready lot is not marked");
            Ens = CloudedCore.kEnsurePending; EnsNs = 0; SgReplayUnbound(null, 10);
            Ok(sCbChecks[0].Unbound == 1 && CloudedIc.Marks.Contains("+10"), "ceiling: start-ups still queued count too");
            // one lost plus one extra: the count is right, the census is not. Trip and failed copy: still marked, copied first
            Reset(); SgShortReset(); CloudedIc.Marks.Clear(); c = Ceil(10, 3); Count = 3; Classes = 2; SgJudge(c, null, null, 0); sCbChecks.Clear();
            Ok(sSgUnsure.Count == 1 && !CloudedIc.Marks.Contains("-10"), "ceiling: lost plus extra stays marked");
            sSgName = "town"; CloudedIc.Copies = 0; CloudedIc.CopyNow = 1;
            Ok(SgKeepWrite(true, "travel save", W0) == 0 && CloudedIc.Copies == 1, "ceiling: a trip copies first");
            Reset(); SgShortReset(); c = Ceil(10, 3); Count = 3; Classes = 2; SgJudge(c, null, null, 0); sCbChecks.Clear(); sSgName = "town"; CloudedIc.Copies = 0; CloudedIc.CopyNow = -1; CloudedIc.Marks.Clear(); Order.Clear();
            Ok(SgKeepWrite(false, "save", W0) == 0 && Written() && SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 1 && !CloudedIc.Marks.Contains("-10"), "ceiling: a failed copy never refuses, is not taken again from the written file, the mark stays");
            Reset(); SgShortReset(); c = Ceil(10, 3); Count = 3; Classes = 2; SgJudge(c, null, null, 0); sCbChecks.Clear(); sSgName = "town"; CloudedIc.Copies = 0;
            Ok(SgKeepWrite(true, "travel save", W0) == 0 && SgKeepWrite(true, "travel save", W0) == 0 && CloudedIc.Copies == 2, "ceiling: a trip tries its failed copy again");
            Reset(); SgShortReset(); CloudedIc.Marks.Clear(); c = Ceil(10, 3); Count = 3; SgNoScript(10, "t"); SgJudge(c, null, null, 0); SgCeilingClear(new SgEntry { K = c, Id = 10 });
            Ok(!CloudedIc.Marks.Contains("-10"), "ceiling: a script-less lot keeps the mark");
            Reset(); SgShortReset(); CloudedIc.Marks.Clear(); c = Ceil(10, 3); Count = 3; Classes = 2;
            SgCeilingClear(new SgEntry { K = c, Id = 10, Unproven = true }); Ok(!CloudedIc.Marks.Contains("-10") && sSgUnsure.ContainsKey(10), "ceiling: an unproven entry is not cleared, it gets a copy");
            // short at the judge, right count and other classes at the save: the entry goes, the copy comes first
            Reset(); SgShortReset(); CloudedIc.Marks.Clear(); c = Ceil(10, 3); Count = 2; SgJudge(c, null, null, 0); sCbChecks.Clear(); Count = 3; Classes = 2; sSgName = "town"; CloudedIc.Copies = 0; CloudedIc.CopyNow = 1;
            Ok(!SgRefuse(false, "save") && sSgShort.Count == 0 && SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 1 && !CloudedIc.Marks.Contains("-10"), "ceiling: short then other census is copied before the write");
            // whole at the replay: no mark, whatever the start-ups add later; count alone is not whole
            Reset(); SgShortReset(); CloudedIc.Marks.Clear(); Rows.Add(10); sCbChecks.Add(c = K(10, 3)); Ens = CloudedCore.kEnsureUnbound; EnsNs = 2; Count = 3; Classes = 1; SgReplayUnbound(null, 10); Count = 5; Classes = 2; SgJudge(c, null, null, 0);
            Ok(c.Unbound == 0 && !CloudedIc.Marks.Contains("+10") && sSgUnsure.Count == 0, "ceiling: whole at the replay is never marked");
            CloudedIc.Marks.Clear(); c.Unbound = 0; Count = 3; SgReplayUnbound(null, 10);
            Ok(c.Unbound == 2 && CloudedIc.Marks.Contains("+10"), "ceiling: right count, other classes is marked");
            CloudedIc.Marks.Clear(); sSgOff = true; SgReplayUnbound(null, 10); sSgOff = false;
            Ok(CloudedIc.Marks.Count == 0, "ceiling: guard off marks nothing");
            bool reset = false; EnsReset = true; try { SgReplayUnbound(null, 10); } catch (Sims3.SimIFace.ResetException) { reset = true; } EnsReset = false;
            Ok(reset, "ceiling: a reset passes the replay check");
            Reset(); SgShortReset(); c = Ceil(10, 3); Live = shorter; SgJudge(c, src, null, 0); reset = false; ResetLive = true; try { SgCeilingLate(10); } catch (Sims3.SimIFace.ResetException) { reset = true; } ResetLive = false;
            Ok(reset, "ceiling: a reset passes the late judge");
            // twenty lots back together, all replayed at the ceiling, one of them short: only that one stays marked
            Reset(); SgShortReset(); CloudedIc.Marks.Clear(); List<CbCheck> all = new List<CbCheck>();
            for (ulong i = 100; i < 120; i++) all.Add(Ceil(i, 3));
            foreach (CbCheck a in all) { Count = a.Id == 107 ? 2 : 3; SgJudge(a, null, null, 0); }
            Ok(CloudedIc.Marks.FindAll(m => m[0] == '-').Count == 19 && !CloudedIc.Marks.Contains("-107") && sSgShort.Count == 1 && sSgUnsure.Count == 0, "ceiling: 20 lots, 19 false marks clear by themselves");
            CloudedIc.CopyNow = copyWas; sSgName = nameWas; Reset(); SgShortReset();
        }
        static string Unjudged() { List<string> r = Diag.FindAll(l => l.StartsWith("save-guard: not judged by id ")); Diag.Clear(); return string.Join("|", r.ToArray()); }
        static bool ShortcutOn(string s) { return On; }
        static bool Release;   // the real gate under release settings (ReleaseSettings)
        static bool ScOn() { return Release ? SaveAllCore.On(On, Instantiator.kCloudedSaveComplete, Instantiator.kCloudedNoEmptyLot) : Complete; }
        static bool CslNative() { return true; }
        static bool CslDeferred(ulong id) { return Def.Contains(id); }
        static readonly List<ulong> Back = new List<ulong>();   // lots whose released dead Sims were asked back
        static void CiLotIn(ulong id, int rc) { Back.Add(id); }
        static readonly List<ulong> Graves = new List<ulong>(), Stuck = new List<ulong>(); static bool GraveThrows;   // lots with held dead Sims; Stuck: no live urn takes the Sim
        static List<ulong> CiUrnLots() { return new List<ulong>(Graves); }
        static bool HhLot, Saving;   // docs/1074 repair stubs
        static bool RkHouseholdLot(Lot lot, Household hh) { return HhLot; }
        static bool SimOn, SimHome; static bool RkExemptSimOn(Lot lot, bool homeOnly = false) { return SimHome || !homeOnly && SimOn; }
        static bool SaveInProgress() { return Saving; }
        static bool CiUrnsHeld(ulong id) { return Graves.Contains(id); }
        static void CiUrnsBack(ulong id, bool isIn) { if (GraveThrows) { GraveThrows = false; throw new InvalidOperationException(); } Back.Add(isIn ? id : id + 1000); if (!Stuck.Contains(id)) Graves.Remove(id); }
        static string GravesAt(bool travel, string kind) { Back.Clear(); Log.Clear(); SgRefuse(travel, kind); Back.Sort(); return string.Join(",", Back.ConvertAll(v => v.ToString()).ToArray()); }
        static long CbNowUs() { return DateTime.UtcNow.Ticks / 10; }
        static int CbIndex(ulong id) { return Rows.IndexOf(id); }
        static Dictionary<ulong, int> sCbFails = new Dictionary<ulong, int>();
        static void In(string how, ulong id) { How.Add(how); if (--PageInAfter <= 0) Rows.Remove(id); else { int f; sCbFails.TryGetValue(id, out f); sCbFails[id] = f + 1; } }
        static void RcSavePageInLot(ulong id) { In("rc", id); }
        static bool WaitOnly, Homes, SimPending; // Homes: the lots out are NPC homes and no household is active (CbClearEnsure's rule)
        static bool HomeLoads() { return CloudedCore.BornHouseholdPageIn(true, CloudedCore.PageInScopeKnown(false, false, true, false, SimPending), false, false); }
        static bool CbPageIn(ulong id, string why) { if (sSgLastTry != 0 ? ResetLast : ResetPage) throw new Sims3.SimIFace.ResetException(); if (Homes && !HomeLoads()) { How.Add("wait"); if (!WaitOnly) { int f; sCbFails.TryGetValue(id, out f); sCbFails[id] = f + 1; } return false; } /* WaitOnly: deferred; else the settle wait ran out, a counted failure */ if (sSgLastTry != 0) { How.Add("last" + (sSgLastTry == id ? id : 0)); Rows.Remove(id); return true; } In("cb", id); return true; }
        static bool ResetLive; static List<string> RcCensus(ulong id, List<ulong> ids)
        { if (ResetLive) throw new Sims3.SimIFace.ResetException();
            if (Throws) throw new InvalidOperationException();
            ulong v;
            if (ids != null) foreach (string s in Live) if (CloudedSaveGuardCore.Id(s, out v)) ids.Add(v);
            return new List<string>(Live);
        }
        static readonly List<ulong> Fruit = new List<ulong>();   // RcRandom: plant fruit the page-in made anew
        static bool RcRandom(ulong o) { return Fruit.Contains(o); }
        static Dictionary<ulong, bool> HsSkip(ulong id) { return Sail; }
        static List<ulong> CbTreeMergedIds(ulong lot, List<ulong> saved, List<ulong> now, List<ulong> twins) { return saved.FindAll(Merged.Contains); }
        static List<ulong> CbStationsNow(ulong id, List<ulong> want, List<ulong> ids, List<ulong> drop) { drop.AddRange(Drop); return StationNull ? null : new List<ulong>(); }
        static CloudedCore.IdLedger CbCarryLedger(ulong id) { return null; }
        static CbLotState CbStateMk(Lot lot, ulong id, Dictionary<ulong, bool> sp, string via, CloudedCore.IdLedger l) { if (Throws) throw new InvalidOperationException(); return new CbLotState { Count = Count, Census = Classes }; }
        static int Delta, TreeN, LeftN;   // count corrections of CbFinish; Delta is used up unless kept
        static void CwtPassAdjust(ulong id, CbLotState st, bool keep = false) { st.Count += Delta; if (!keep) Delta = 0; }
        static int CbPageInTreeMerged(ulong id, CbLotState st) { st.Count += TreeN; return TreeN; }
        static void CbLeftDuringWait(ulong id, CbLotState st) { st.Count += LeftN; }
        static bool CarryExempt(Lot lot) { return Exempt.Contains(lot.LotId); }
        public static List<string> Order = new List<string>(), Notices = new List<string>();   // what the full-copy write did, in order; the player's notices
        static void BuDestroyAtWrite() { } static readonly List<ulong> sSgKeepUrn = new List<ulong>();
        static void SgNotice(string text) { Notices.Add(text); Order.Add("notice"); }
        static bool LiveCb = true;
        static bool CbLive() { return LiveCb; }
        static bool UrnLost; static bool BuSaveRefuse(bool travel, string kind) { return UrnLost; }

        // ---- checks ----
        static int sBad, sN;
        static void Ok(bool b, string what) { if (!b) Console.WriteLine("  did=" + string.Join(",", Order.ToArray()) + " kept=" + SaveRun.Cur.sSgKeepOld + " notices=" + string.Join(" # ", Notices.ConvertAll(n => n.Length > 70 ? n.Substring(0, 70) : n).ToArray())); sN++; if (!b) { sBad++; Console.WriteLine("FAIL " + what); } }
        static string L(ulong id, string cls) { return RecloudCore.CensusLine(id, cls); }
        static List<string> Ls(params string[] s) { return new List<string>(s); }
        static List<ulong> Us(params ulong[] s) { return new List<ulong>(s); }
        static bool Logged(string part) { return Log.Exists(l => l.Contains(part)); }

        static void Reset()
        { Late = false; SaveRun.Cur = new SaveRun(); SaveRun.SepBegin(5); Sims3.Gameplay.GameStates.MovingWorldName = null; sSgNoRun = false; sSgNoCopy.Clear(); sCbFails.Clear();
            Alive.Clear(); Kept.Clear(); Rows.Clear(); Paged.Clear(); Live = new List<string>(); Log.Clear(); Diag.Clear(); Classes = 1; How.Clear(); Def.Clear(); Merged.Clear(); Drop.Clear(); Exempt.Clear();
            Release = false; Complete = On = sSaveBarrier = true; Throws = StationNull = sCarryRedo = sSgOff = sSgFailIn = false; PageInAfter = 0; ResetPage = ResetLast = false; Count = Delta = TreeN = LeftN = 0; Sail = null; sSgSaved = null;
            CloudedIc.All = CloudedIc.OnSaved = uint.MaxValue; CloudedIc.DefN = 3; CloudedIc.V = 19;
            sCarry.Clear(); sCbChecks.Clear(); sRcLots.Clear(); sCbMarkIds.Clear(); sCbMarkClasses.Clear(); sCbKept.Clear();
            CloudedIc.CountThrows = Instantiator.kCloudedSavePageInFirst = false; CloudedIc.CopyNow = CloudedIc.AsideNow = -1; CloudedIc.Backstop = 0; SgTarget("town", true);   // every write has a save name (CnSave)
            Instantiator.kCloudedSaveRefuseShort = true; SgShortReset(); SgBegin(); Log.Clear();
        }

        static List<string> Lost(List<string> src, List<string> live, List<ulong> gone, params ulong[] valid)
        {
            List<ulong> ids = new List<ulong>(); ulong v;
            foreach (string s in live) if (CloudedSaveGuardCore.Id(s, out v)) ids.Add(v);
            return CloudedSaveGuardCore.Lost(src, ids, live, gone, o => Array.IndexOf(valid, o) >= 0);
        }

        static void Core()
        {
            int pg = (int)CloudedCore.kFlagPaged;
            Ok(!CloudedSaveGuardCore.Out(true, true, pg, true), "carried is not out");
            Ok(CloudedSaveGuardCore.Out(false, true, 0, false), "deferred is out");
        Ok(CloudedSaveGuardCore.RepairRetry(-30) && !CloudedSaveGuardCore.RepairRetry(-25), "a lot gone mid-load (-30) keeps the repair try");
            Ok(CloudedSaveGuardCore.Out(false, false, pg, false), "paged is out");
            Ok(CloudedSaveGuardCore.Out(false, false, 0, true) && !CloudedSaveGuardCore.Out(false, false, 0, false), "born row only in complete mode");
            Ok(CloudedSaveGuardCore.Lower(4, 5) && CloudedSaveGuardCore.Lower(-1, 5) && !CloudedSaveGuardCore.Lower(5, 5) && !CloudedSaveGuardCore.Lower(6, 5), "lower");
            Ok(!CloudedSaveGuardCore.Lower(-1, 0), "nothing to compare with");
            List<string> src = Ls(L(1, "A"), L(2, "A"), L(3, "B"));
            List<ulong> no = new List<ulong>();
            Ok(Lost(src, src, no).Count == 0, "all there");
            // same count, one lost: the count rule alone missed this
            Ok(string.Join(",", Lost(src, Ls(L(1, "A"), L(2, "A"), L(9, "C")), no).ToArray()) == L(3, "B"), "another class does not replace");
            Ok(Lost(src, Ls(L(1, "A"), L(2, "A")), no, 3).Count == 0, "alive elsewhere");
            Ok(Lost(src, Ls(L(1, "A"), L(2, "A"), L(9, "B")), no).Count == 0, "replaced");
            Ok(Lost(src, Ls(L(9, "A"), L(3, "B")), no).Count == 1, "one new object replaces one");
            Ok(Lost(src, Ls(L(1, "A"), L(3, "B")), no).Count == 1, "an old object of the class is no replacement");
            Ok(Lost(src, Ls(L(1, "A"), L(3, "B")), Us(2)).Count == 0, "removed by EA");
            Ok(Lost(Ls(RecloudCore.EffectLine(1, 2)), Ls(), no).Count == 0, "effect lines do not count");
            Ok(Lost(Ls(L(1, "A")), Ls(L(1, "Other")), no).Count == 0, "an object on the lot without a census line of its class");
            Ok(CloudedSaveGuardCore.StillLost(Ls("a", "b"), null).Count == 2 && CloudedSaveGuardCore.StillLost(Ls("a", "b"), Ls("b")).Count == 1, "later look");
            Ok(CloudedSaveGuardCore.Refuses(true, false, false, false, false) && !CloudedSaveGuardCore.Refuses(false, false, false, false, true) && !CloudedSaveGuardCore.Refuses(true, true, false, false, true) && CloudedSaveGuardCore.Refuses(true, false, true, false, true), "refuses");
            Ok(CloudedSaveGuardCore.Refuses(true, false, true, false, false) && !CloudedSaveGuardCore.Refuses(true, false, true, true, true) && !CloudedSaveGuardCore.Refuses(true, false, true, true, false) && !CloudedSaveGuardCore.Refuses(true, true, true, false, false), "household or unknown scope: checked, refused once, never for good, travel only logs");
            Ok(!CloudedSaveGuardCore.NoScriptRefuses(true, CloudedSaveGuardCore.kGame, false) && !CloudedSaveGuardCore.NoScriptRefuses(true, CloudedSaveGuardCore.kBackground, false) && CloudedSaveGuardCore.NoScriptRefuses(false, CloudedSaveGuardCore.kGame, false) && !CloudedSaveGuardCore.NoScriptRefuses(false, CloudedSaveGuardCore.kGame, true), "no scripts: a travel save or town move (ignored) is never refused, a player save that has not asked is");
            Ok(!CloudedSaveGuardCore.NoScriptRefuses(false, CloudedSaveGuardCore.kHold, false) && !CloudedSaveGuardCore.NoScriptRefuses(false, CloudedSaveGuardCore.kMove, false) && CloudedSaveGuardCore.NoScriptRefuses(false, CloudedSaveGuardCore.kBackground, false) && CloudedSaveGuardCore.NoScriptRefuses(false, CloudedSaveGuardCore.kForced, false), "no scripts: the travel hold and the town move never wait; a background or first save before the question is refused");
            {   // a refusal only where the separate-save hook writes it under a new name: a save, a background or first save; never the travel hold or the town move
                bool sep = CloudedSaveGuardCore.Separate; CloudedSaveGuardCore.Separate = true;
                Ok(CloudedSaveGuardCore.RefuseAllowed(CloudedSaveGuardCore.kGame) && CloudedSaveGuardCore.RefuseAllowed(CloudedSaveGuardCore.kBackground) && CloudedSaveGuardCore.RefuseAllowed(CloudedSaveGuardCore.kForced) && !CloudedSaveGuardCore.RefuseAllowed(CloudedSaveGuardCore.kHold) && !CloudedSaveGuardCore.RefuseAllowed(CloudedSaveGuardCore.kMove), "refuse allowed: save, background and first save yes; travel hold and town move no");
                CloudedSaveGuardCore.Separate = sep;
            }
            Ok(CloudedSaveGuardCore.File("town") == "town.sims3" && CloudedSaveGuardCore.File("town.sims3:World") == "town.sims3" && CloudedSaveGuardCore.File("") == null, "file: a save name gets its .sims3 ending once");
            Ok(CloudedSaveGuardCore.SepBase(new string('a', 50)) == new string('a', 40), "separate name: a long name is cut to 40");
            {   // a kept name (docs/1061): a file that is gone has nothing to lose; the earlier SaveName is never another kept name
                SepKept.Reset(); SepKept.Keep("kept", "mine");
                Ok(!SepKept.Refuses("kept", n => false) && !SepKept.Refuses("kept", n => true), "kept name: its file gone, the write goes on and the name is free");
                SepKept.Reset(); SepKept.Keep("a", "b"); SepKept.Keep("b", "c");
                Ok(SepKept.Restore("a") == "", "kept name: the earlier name is not put back when it is kept too");
                SepKept.Reset();
            }
            {   // record skip: several short lots, one refusal in all
                List<ulong> ids = new List<ulong>(); ids.Add(1); ids.Add(2); ids.Add(3);
                Dictionary<ulong, int> ask = new Dictionary<ulong, int>();
                CloudedSaveGuardCore.AskedTogether(ids, ask);
                bool none = ask.Count == 0;   // nobody asked yet: the first save asks once for all
                ask[2] = 5; CloudedSaveGuardCore.AskedTogether(ids, ask);
                Ok(none && ask.Count == 3 && ask[1] == 0 && ask[3] == 0 && ask[2] == 5, "record skip: one refusal for all short lots, later ones count as asked");
            }
            Ok(!CloudedSaveGuardCore.Refuses(true, false, false, true, false) && CloudedSaveGuardCore.Refuses(true, false, false, true, true), "asked before: only the setting refuses again");
            Ok(CloudedSaveGuardCore.Kind(Ls("A.B", "Sims3.Gameplay.Visa.MovingWorldUtil.SaveGameForWorldMove")) == CloudedSaveGuardCore.kMove && CloudedSaveGuardCore.Kind(Ls("X.Passport.SaveWhenModalExits")) == CloudedSaveGuardCore.kForced && CloudedSaveGuardCore.Told(CloudedSaveGuardCore.kForced) && CloudedSaveGuardCore.Quiet(CloudedSaveGuardCore.kForced) && !CloudedSaveGuardCore.Told(CloudedSaveGuardCore.kBackground)
                && CloudedSaveGuardCore.Kind(Ls("Sims3.Gameplay.Core.AutoSave.Simulate")) == CloudedSaveGuardCore.kBackground && CloudedSaveGuardCore.Kind(Ls("A.B")) == "save", "kind");
            Ok(CloudedSaveGuardCore.Ignored(true, "save") && CloudedSaveGuardCore.Ignored(false, CloudedSaveGuardCore.kMove) && !CloudedSaveGuardCore.Ignored(false, CloudedSaveGuardCore.kBackground) && !CloudedSaveGuardCore.Ignored(false, "save"), "ignored");
            Ok(CloudedSaveGuardCore.Partial(-20, 1) && CloudedSaveGuardCore.Partial(-99, 1) && !CloudedSaveGuardCore.Partial(-20, 0) && !CloudedSaveGuardCore.Partial(-7, 1), "partial");
            Ok(CloudedSaveGuardCore.Reason(true, false, false, true, 0) == "page-in not started, only the earlier save holds it" && CloudedSaveGuardCore.Reason(false, false, false, false, -7) == "no Lot object rc=-7" && CloudedSaveGuardCore.Reason(true, true, false, false, -7).StartsWith("household"), "reason");
            Ok(CloudedSaveGuardCore.BesideLost(Ls(L(8, "A"), L(9, "Z")), src, Us(1, 2, 3), o => false).Count == 1, "beside: a dropped twin is no loss");
            Ok(CloudedSaveGuardCore.Doubled(src, Ls(L(8, "A")), Ls(L(1, "A"), L(8, "A"), L(9, "A"), L(10, "A"), L(3, "B"), L(11, "Q"))).Count == 1, "doubled: not the replacement, the one beside or another class");
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static string SaveWhenModalExits() { string k = SgSaveKind(); return k + ""; }

        static bool Written() { SgUnsureWritten(); return true; }
        static void Unsure(ulong id) { Reset(); SgShortReset(); SgUnsure(id); sSgName = "town"; CloudedIc.Copies = 0; CloudedIc.CopyNow = 1; CloudedIc.From = null; Notices.Clear(); Order.Clear(); }
        static CbCheck K(ulong id, long n) { return new CbCheck { Id = id, N = n, C = 1 }; }

        // dead Sims the page-out took off live graves: back before EA's write. Lot 10 is out (fully or half loaded), lot 20 is in and its
        // check still waits (a travel save never waits for it). "1010" = given back as a lot that is out
        static void GraveCases()
        {
            Reset(); Rows.Add(10); Graves.AddRange(Us(10, 20));
            Ok(GravesAt(true, "travel save") == "20,1010" && Graves.Count == 0, "graves: a travel save gives back both");
            Ok(Logged("graves given back before the write lot=0x000000000000000A out=1") && Logged("lot=0x0000000000000014 out=0") && !Logged("in no save"), "graves: one line per lot");
            Ok(GravesAt(true, "travel save") == "", "graves: once");
            Graves.AddRange(Us(10, 20)); Ok(GravesAt(false, CloudedSaveGuardCore.kMove) == "20,1010", "graves: the town move too");
            Graves.AddRange(Us(10, 20)); Ok(GravesAt(false, "save") == "20" && Graves.Count == 1, "graves: a normal save is refused for the lot that is out, its Sims stay held");
            CloudedSaveGuardCore.MoveCancels = true; Ok(GravesAt(false, CloudedSaveGuardCore.kMove) == "", "graves: a move save that is refused"); CloudedSaveGuardCore.MoveCancels = false;
            Stuck.Add(10); Ok(GravesAt(true, "travel save") == "1010" && Logged("ERROR graves lot=0x000000000000000A") && Logged("in no save"), "graves: a Sim without a live grave is named"); Stuck.Clear();
            Graves.Clear(); Graves.AddRange(Us(10, 20)); GraveThrows = true; Ok(GravesAt(true, "travel save") == "20" && Logged("graves threw"), "graves: a throw does not stop the next lot");
            Graves.Clear(); Back.Clear(); Reset();
        }

        // a deferred lot is judged by the ids its save names, not by a count that an extra object can fill up
        static void SavedIds()
        {
            CbCheck k;
            foreach (int rc in new int[] { 0, -21 })
            {
                Reset(); k = K(10, 3); k.Defer = true; Count = 3; CloudedIc.All = 3; CloudedIc.OnSaved = 2;
                Ok(SgLoaded(k, rc, false) == rc && k.RowLost == 1, "saved ids: one lost, rc=" + rc); SgJudge(k, null, null, 0);
                Ok(SgRefuse(false, "save") && Logged("saved-ids lost=1 source=3"), "saved ids: one lost behind an equal count is refused, rc=" + rc);
                SgBegin(); CloudedIc.OnSaved = 1; Ok(SgRefuse(false, "save") && Logged("saved-ids lost=2 source=3"), "saved ids: asked again at every save");
                SgBegin(); CloudedIc.OnSaved = 3; Ok(!SgRefuse(false, "save") && sSgShort.Count == 0, "saved ids: back again, the save goes on");
            }
            Reset(); k = K(10, 3); k.Defer = true; Count = 3; CloudedIc.All = CloudedIc.OnSaved = 3; SgLoaded(k, 0, false); SgJudge(k, null, null, 0);
            Ok(k.RowLost == 0 && sSgShort.Count == 0 && Unjudged() == "" && !SgRefuse(false, "save"), "saved ids: the exact set passes");
            CloudedIc.OnSaved = 2; SgJudge(k, null, null, 0); Ok(sSgShort.Count == 0 && !SgRefuse(false, "save"), "saved ids: what a Sim takes after the load is no loss");
            CloudedIc.All = uint.MaxValue; Ok(SgRowLost(10) == 0, "saved ids: no id list (older save)"); CloudedIc.All = 3; CloudedIc.OnSaved = uint.MaxValue; Ok(SgRowLost(10) == 0, "saved ids: lot not readable");
            CloudedIc.OnSaved = 2; CloudedIc.V = 18; Ok(SgRowLost(10) == 0, "saved ids: an older native does not know them"); CloudedIc.V = 19; Ok(SgRowLost(10) == 1, "saved ids: this one does");
            CloudedIc.All = uint.MaxValue; k = K(10, 3); k.Defer = true; Count = 2; SgLoaded(k, 0, false); SgJudge(k, null, null, 0); Ok(SgRefuse(false, "save") && Logged("objects=2 source=3"), "saved ids: an older save keeps the count rule");
            Reset(); CloudedIc.All = 3; CloudedIc.OnSaved = 2; k = K(10, 3); SgLoaded(k, 0, false); Ok(k.RowLost == 0, "saved ids: a born row is not asked");
            k.Defer = true; Ok(SgLoaded(k, -7, false) == -7 && k.RowLost == 0, "saved ids: a refused page-in is not asked");
            // load-now: no check comes for the lot, the verdict is made there
            Reset(); Count = 3; CloudedIc.All = 3; CloudedIc.OnSaved = 2; SgRowShort(10); Ok(sSgShort.Count == 1 && SgRefuse(false, "save") && Logged("saved-ids lost=1 source=3"), "load-now: a lost object is refused at the next save");
            // review F7: the row of a lot that is not in the town ended at load-now: one line, nothing held
            Reset(); LotManager.None = 10; CloudedIc.All = 3; CloudedIc.OnSaved = 0; OnLot = -1; SgRowShort(10);
            Ok(sSgShort.Count == 0 && Log.Count == 1 && Logged("load-now ended the row of lot=0x000000000000000A, which is not in the town") && !SgRefuse(false, "save") && !SgRefuse(false, CloudedSaveGuardCore.kHold), "load-now: a lot that is gone is named once, no save or trip held");
            Reset(); LotManager.None = 10; CloudedIc.All = 3; CloudedIc.OnSaved = 0; OnLot = 0; SgRowShort(10); Ok(sSgShort.Count == 1, "load-now: a lot native still counts is judged");
            Reset(); LotManager.None = 0; CloudedIc.All = 3; CloudedIc.OnSaved = 0; OnLot = -1; SgRowShort(10); Ok(sSgShort.Count == 1, "load-now: a lot the town has is judged"); OnLot = 0;
            Reset(); Count = 2; CloudedIc.All = CloudedIc.OnSaved = 3; OnLot = 3; SgRowShort(10); Ok(sSgShort.Count == 0 && !SgRefuse(false, "save"), "load-now: every saved id in, nothing to judge");
            // one too many (native -21 with every saved id there): doubled by the load, refused like a short lot; what stood there before is not
            Reset(); CloudedIc.All = CloudedIc.OnSaved = 3; OnLot = 4;
            Ok(SgRowExtra(10, -1) == 1 && SgRowExtra(10, 0) == 1 && SgRowExtra(10, 1) == 0, "one too many: counted, what stood there before is not");
            CloudedIc.V = 18; Ok(SgRowExtra(10, 0) == 0, "one too many: an older native does not know the ids"); CloudedIc.V = 19;
            CloudedIc.All = uint.MaxValue; Ok(SgRowExtra(10, 0) == 0, "one too many: no id list, the count rule decides"); CloudedIc.All = 3;
            CloudedIc.OnSaved = uint.MaxValue; Ok(SgRowExtra(10, 0) == 0, "one too many: lot not readable"); CloudedIc.OnSaved = 3;
            OnLot = -1; Ok(SgRowExtra(10, 0) == 0, "one too many: no lot"); OnLot = 4;
            k = K(10, 3); k.Defer = true; Count = 4; k.RowExtra = SgRowExtra(10, 0); SgJudge(k, null, null, 0);
            Ok(SgRefuse(false, "save") && Logged("saved-ids extra=1 source=3"), "one too many: a page-in that doubled an object is refused");
            OnLot = 3; SgBegin(); Ok(SgRefuse(false, "save"), "one too many: judged at the load, not asked again (scripts make objects)");
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; CloudedIc.All = CloudedIc.OnSaved = 3; OnLot = 4; Count = 4; k = K(10, 3); k.Defer = true; k.RowExtra = SgRowExtra(10, 0); SgJudge(k, null, null, 0);
            Ok(SgRefuse(false, "save"), "one too many, release default: the first save is refused"); SgBegin(); Ok(!SgRefuse(false, "save") && Logged("not refused: written as it is"), "one too many, release default: then written");
            Reset(); CloudedIc.All = CloudedIc.OnSaved = 3; OnLot = 4; Count = 4; SgRowShort(10);
            Ok(sSgShort.Count == 1 && SgRefuse(false, "save") && Logged("saved-ids extra=1 source=3"), "load-now: one too many is refused at the next save");
            OnLot = 0;
            Reset();
        }

        // docs/1072: clouding on, kCloudedSaveComplete=False: a plain born lot is still paged in; a stuck one is copied, told once, and the save goes
        static void BackstopCases()
        {
            Reset(); Notices.Clear(); CloudedIc.Backstop = -2; SaveRun.Cur.sSgKeepOld = false; SgKeepWrite(false, "save", W0); Ok(NewNameOrTold(), "backstop: an unwritten save gets a new name, else is told");
            Reset(); Notices.Clear(); CloudedIc.Backstop = 3; SgKeepWrite(false, "save", W0); Ok(SaveRun.Cur.sSgCopied && Notices.Contains(SgRenamed(sSgName + ".sims3")), "backstop: a set aside is told"); CloudedIc.Backstop = 0;
            // SgReplaced reads op 26 after this: what was told here must be gone there, a split save (4) must not
            CloudedIc.Backstop = 3; CloudedIc.Kept = 1; SgBackstopTell("save"); Ok(CloudedIc.Kept == 0, "backstop: a rename is told once");
            CloudedIc.Backstop = -2; CloudedIc.Kept = 3; SgBackstopTell("save"); Ok(CloudedIc.Kept == 0, "backstop: an unwritten save is told once");
            CloudedIc.Kept = 4; SgBackstopTell("save"); Ok(CloudedIc.Kept == 4, "backstop: a split save is still told");
            CloudedIc.Backstop = 0; CloudedIc.Kept = 1; SgBackstopTell("save"); Ok(CloudedIc.Kept == 1, "backstop: a copy it did not tell stays to tell"); CloudedIc.Kept = 0;
            // docs/12393: with SaveHook over the save each "not written" asks for its retry under a new name and says nothing; without it the player is told
            foreach (bool hook in new bool[] { true, false }) foreach (string way in new string[] { "backstop", "no copy", "native", "move" })
            {
                Reset(); RuleReset(); SgShortReset(); SaveRun.MoveReset(); SaveRun.Cur = new SaveRun(); sSgName = "town"; CloudedSaveGuardCore.Separate = true; Notices.Clear();
                if (hook) SaveRun.SepBegin(5);
                SaveRun.Cur.SepJoin(5);
                string kind = way == "move" ? CloudedSaveGuardCore.kMove : "save";
                if (way == "backstop") CloudedIc.Backstop = -2;
                else { Rows.Add(10); sSgKeepOut.Add(10); if (way == "no copy") { CloudedIc.Armed = 0; CloudedIc.CopyNow = CloudedIc.AsideNow = -1; } else CloudedIc.KeepRes = -2; }
                SgKeepWrite(false, kind, delegate { return 11u; });
                Ok(SaveRun.Cur.sSgKeepOld == hook && Told("Not saved under this name") == !hook, "not written, " + way + ", SaveHook " + hook + ": " + (hook ? "new name" : "told"));
                CloudedIc.Backstop = 0; CloudedIc.Armed = CloudedIc.KeepRes = 1; CloudedIc.CopyNow = 1; CloudedIc.AsideNow = 1;
            }
            SaveRun.MoveReset(); SaveRun.Cur = new SaveRun(); Reset(); RuleReset(); SgShortReset(); CloudedSaveGuardCore.Separate = false;
        }

        static void ReleaseSettings()
        {
            RuleReset(); Release = true; Instantiator.kCloudedSaveComplete = false; Instantiator.kCloudedNoEmptyLot = true;
            List<ulong> paged = new List<ulong>(); Rows.Add(10); PageInAfter = 1; sSgT0 = 0;
            Ok(SgOut().Count == 1 && SgRetry(false, paged) == 1 && paged.Contains(10) && SgOut().Count == 0, "release settings: a born lot is paged in before the save");
            Order.Clear(); Notices.Clear(); Ok(SgKeepWrite(false, "save", W0) == 0 && Did() == "write" && Notices.Count == 0, "release settings: paged in, plain write");
            RuleReset(); Release = true; Rows.Add(10); PageInAfter = 1000; paged.Clear(); sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs + 200;
            SgRetry(false, paged); Order.Clear(); Notices.Clear();
            SgWriteJudge(false, "save", true);   // the real one, from CloudedSaveBarrier.cs
            Ok(How.Count >= 1 && SgKeepWrite(false, "save", W0) == 0 && Did() == "carry12,write,carry13,notice" && Notices.Count == 1, "release settings: stuck lot: full copy, one notice, the save goes");
            RuleReset(); Release = true; Instantiator.kCloudedNoEmptyLot = false; Rows.Add(10);
            Ok(SgOut().Count == 0, "both switches off: the lot is not looked at (the fault)"); Release = false;
        }

        static void Game()
        {
            GraveCases();
            List<string> src = Ls(L(1, "A"), L(2, "B"), L(3, "C"));
            // SgOut
            Reset(); Rows.AddRange(Us(10, 11, 12)); Def.Add(10); sCarry[11] = true;
            Ok(SgOut().Count == 2 && !SgOut().Contains(11), "SgOut: all but the carried one");
            sSgOff = true; Ok(SgOut().Count == 1 && SgOut()[0] == 10, "SgOut: guard off = deferred only");
            // lot-source-keep-1227: the earlier save of a deferred lot is copied once per name; a failed copy is reported and tried again
            Reset(); Rows.Add(10); Def.Add(10); sSgOutKept.Clear(); CloudedIc.Copies = 0; CloudedIc.CopyNow = -1;
            Ok(SgCopyDeferred(false) == -1 && SgCopyDeferred(false) == -1 && CloudedIc.Copies == 2 && CloudedIc.From == "town.sims3", "deferred copy: a failure is reported, not remembered");
            CloudedIc.CopyNow = 1; Ok(SgCopyDeferred(false) == 1 && SgCopyDeferred(false) == 0 && CloudedIc.Copies == 3, "deferred copy: one copy per save name");
            Def.Clear(); sSgOutKept.Clear(); Ok(SgCopyDeferred(false) == 0 && CloudedIc.Copies == 3, "deferred copy: no deferred lot, no copy"); CloudedIc.CopyNow = -1;
            Def.Add(10); sSgOutKept[10] = "|town|"; string sn0 = sSgName; sSgName = "town2"; CloudedIc.CopyNow = 1; CloudedIc.Copies = 0; Ok(SgCopyDeferred(false) == 1 && CloudedIc.Copies == 1 && CloudedIc.From == "town2.sims3", "deferred copy: a copy for one save name does not count for another"); sSgName = sn0; Def.Clear(); sSgOutKept.Clear(); CloudedIc.CopyNow = -1;
            // the early copy of a file written without its copy is said as late at the write, never as an earlier safety copy
            RuleReset(); SgShortReset(); sSgName = "town"; Rows.Add(10); Def.Add(10); sSgKeepOut.Add(10); sSgNoCopy["|town|"] = true; CloudedIc.CopyNow = 1; Notices.Clear(); SgKeepWrite(false, "save", W0);
            Ok(Logged("full copy first, of a file written without one"), "early copy of a file written without one: late"); CloudedIc.CopyNow = -1; Reset(); SgShortReset(); sSgNoCopy.Clear(); sSgOutKept.Clear(); Def.Clear();
            CloudedIc.Marks.Clear(); SgMarkBad(10, true); SgMarkBad(10, false); Ok(string.Join(",", CloudedIc.Marks.ToArray()) == "+10,-10", "bad mark: ops 20 and 21");
            // only count and classes both equal clear the mark: one extra is no refusal, but no proof either
            Reset(); CbCheck m = K(10, 3); m.Defer = true; Count = 4; CloudedIc.Marks.Clear(); SgJudge(m, null, null, 0); Ok(sSgShort.Count == 0 && CloudedIc.Marks.Count == 0, "bad mark: not judged keeps it");
            Count = 3; SgJudge(m, null, null, 0);
            Ok(string.Join(",", CloudedIc.Marks.ToArray()) == "-10", "bad mark: a proven whole lot clears it"); 
            // SgRetry: both ways in, until the lot is in
            Reset(); Rows.Add(10); sRcLots[10] = new RcLot { Census = src }; PageInAfter = 2;
            List<ulong> paged = new List<ulong>();
            Ok(SgRetry(false, paged) == 1 && Rows.Count == 0 && string.Join(",", How.ToArray()) == "rc,cb" && paged.Contains(10) && Logged("save retry tries=2 left=0 "), "SgRetry: " + string.Join(",", How.ToArray()));
            Reset(); Rows.Add(10); PageInAfter = 1000; sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs + 200;
            Ok(SgRetry(false, paged) == 0 && How.Count >= 1 && SgOut().Count == 1, "SgRetry: ceiling, at least one attempt");
            // a task that cannot sleep any more (after a reset): the loop must not freeze the game up to its ceiling
            Reset(); Rows.Add(10); PageInAfter = 1000000000; sSgT0 = 0;
            Simulator.OnSleep = delegate { throw new NotSupportedException(); };
            int f0 = Environment.TickCount;
            SgRetry(false, paged);
            Ok(Environment.TickCount - f0 < 3000, "SgRetry: a Sleep that keeps throwing ends the loop, ms=" + (Environment.TickCount - f0));
            Reset(); Rows.Add(10); PageInAfter = 1000000000; sSgT0 = 0;
            Simulator.OnSleep = delegate { throw new Sims3.SimIFace.ResetException(); };
            bool up = false;
            try { SgRetry(false, paged); } catch (Sims3.SimIFace.ResetException) { up = true; }
            Simulator.OnSleep = null;
            Ok(up, "SgRetry: a destroyed save task is passed on");
            Reset(); Rows.Add(10); ResetPage = true; sSgT0 = 0; up = false;
            try { SgRetry(false, paged); } catch (Sims3.SimIFace.ResetException) { up = true; }
            Ok(up, "SgRetry: a destroyed task in a page-in is passed on");
            Reset(); Rows.Add(10); Def.Add(10); ResetLast = true; up = false;
            try { SgLastTry(paged); } catch (Sims3.SimIFace.ResetException) { up = true; }
            Ok(up && sSgLastTry == 0, "SgLastTry: a destroyed task in a page-in is passed on");
            // a save with no household left: the NPC homes load in its retry, nothing is out, the write goes ahead; a Sim about to be selected waits
            Reset(); Rows.AddRange(Us(10, 11)); Def.AddRange(Us(10, 11)); Homes = true;
            Ok(SgRetry(false, paged) == 2 && SgOut().Count == 0 && !SgRefuse(false, "save"), "no household: the homes load and the save goes ahead, not refused");
            Reset(); Rows.Add(10); Def.Add(10); SimPending = true; sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs + 200;
            Ok(SgRetry(false, paged) == 0 && SgOut().Count == 1, "a Sim about to be selected: the home waits"); Homes = SimPending = false;
            Ok(AliveN >= How.Count && AliveN > 0, "SgRetry: every attempt refreshes the save gate");
            // re-cloud: same count, other object = refused, at every save
            Reset(); CbCheck k = K(10, 3); Live = Ls(L(1, "A"), L(2, "B"), L(9, "X"));
            SgJudge(k, src, null, 0);
            Ok(SgRefuse(false, "save") && Logged("lot=0x000000000000000A lost=1 source=3 first " + L(3, "C")) && Logged("save refused"), "short re-clouded lot refused");
            SgBegin(); Ok(SgRefuse(false, "save"), "second save refused too");
            // what leaves later does not count, the lot heals when the lost one is replaced
            Live = Ls(L(1, "A"), L(8, "C")); SgBegin(); Ok(!SgRefuse(false, "save") && sSgShort.Count == 0, "replaced later = whole; a later loss never refuses");
            SgJudge(k, src, null, 0); Ok(sSgShort.Count == 1, "short again"); SgShortReset(); Ok(!SgRefuse(false, "save"), "world quit clears");
            // review F6: a household or unknown-scope lot is checked too: refused once (also with the test setting), then written after a full copy
            Reset(); Exempt.Add(10); SgJudge(K(10, 3), src, null, 0); Notices.Clear(); Order.Clear();
            Ok(SgRefuse(false, "save") && Logged("(save refused: EA keeps the old file) household or unknown scope"), "household / unknown scope: the first save is refused");
            SgBegin(); Order.Clear(); Ok(!SgRefuse(false, "save") && Logged("(not refused: written as it is) household or unknown scope") && SgKeepWrite(false, "save", W0) == 0 && Did() == "carry12,notice,write,carry13", "household / unknown scope: never refused for good, copied first");
            Exempt.Clear(); SgBegin(); Ok(SgRefuse(false, "save"), "the test setting: another lot is refused at every save");
            // two lots, the first in the list household, the second not
            Reset(); Exempt.Add(10); SgJudge(K(10, 3), src, null, 0);
            SgJudge(K(11, 3), src, null, 0); Ok(SgRefuse(false, "save"), "another short lot still refuses");
            Reset(); SgJudge(K(11, 3), src, null, 0); Ok(!SgRefuse(true, "travel save") && Logged("town move: not refused"), "travel only logs");
            // not judged
            // a loss in play: counted and logged once, the next save asks
            Reset(); sSaveBarrier = false; int p0 = sC[9335]; SgJudge(K(10, 3), src, null, 0);
            Ok(sSgShort.Count == 1 && sC[9335] == p0 + 1 && Logged("kind=play"), "in play: counted"); sSaveBarrier = true; SgBegin(); Ok(SgRefuse(false, "save"), "in play: the next save asks");
            SgJudge(K(11, 3), src, null, 0); Ok(sC[9335] == p0 + 1, "in a save: not counted as a loss in play");
            // partial load: kept out, not retried, named; an empty lot and another result are none
            Reset(); Rows.Add(10); sRcLots[10] = new RcLot { Census = src }; OnLot = 2; Live = Ls(L(1, "A"), L(2, "B")); SgPageInEnd(K(10, 3), -20);
            Ok(sSgPartial.ContainsKey(10) && sSgShort.Count == 1 && Logged("loaded only in part rc=-20") && SgOutReason(10) == "partial load rc=-20", "partial load: " + SgOutReason(10));
            Ok(SgRetry(false, new List<ulong>()) == 0 && How.Count == 0 && SgOut().Count == 1, "partial load: not waited for, still out");
            // with the native skip it is tried again; still in part = still out, named once; the whole load clears mark, entry and question
            Ok(SgHold(10) && !SgHold(11) && SgSpawns(10, new List<GameObject> { new GameObject() }).Count == 0 && SgSpawns(11, new List<GameObject> { new GameObject() }).Count == 1, "partial load: held, no spawns on it");
            CloudedIc.Skip = true; Ok(!SgHold(10), "partial load: the skip is there"); PageInAfter = 1000; sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs + 200;
            Ok(SgRetry(false, new List<ulong>()) == 0 && How.Count >= 1 && SgOut().Count == 1, "partial load: tried, still out"); Log.Clear(); SgPageInEnd(K(10, 3), -20);
            Ok(Log.Count == 0 && sSgShort.Count == 1 && sSgPartial.ContainsKey(10) && SgRefuse(false, "save") && sSgAsked.ContainsKey(10), "partial load again: refused, no second line");
            PageInAfter = 1; sSgT0 = 0; Ok(SgRetry(false, new List<ulong>()) == 1, "partial load: the retry gets it in"); SgPageInEnd(K(10, 3), 0);
            Ok(sSgPartial.Count == 0 && sSgShort.Count == 0 && sSgAsked.Count == 0 && Logged("the rest of its page is in"), "partial load: healed");
            SgPageInEnd(K(10, 3), -99); Ok(Logged("the rest is tried again"), "partial load: the line says it"); SgPageInEnd(K(10, 3), -21); Ok(sSgPartial.Count == 0, "partial load: -21 is in"); CloudedIc.Skip = false;
            Reset(); SgJudge(K(10, 3), src, null, 0); SgPageInEnd(K(10, 3), 0); Ok(sSgShort.Count == 1, "another page-in drops no verdict"); Reset(); OnLot = 2; SgPageInEnd(K(10, 3), -20); Ok(Logged("no second load"), "partial load: the line without the skip");
            SgShortReset(); Ok(sSgPartial.Count == 0, "partial load: world quit clears");
            ShortPageIn();
            SgPageInEnd(K(10, 3), 0); SgPageInEnd(K(10, 3), -21); SgPageInEnd(K(10, 3), -7); Ok(sSgPartial.Count == 0 && SgOutReason(10) == "objects beside it rc=-7", "refused is not partial");
            OnLot = 2; SgPageInEnd(K(10, 3), -24); Ok(sSgNoScript.ContainsKey(10) && SgHold(10) && sSgPartial.Count == 0, "a page-in with a script unbound: no second load, the save asks"); Reset(); OnLot = 2;
            Reset(); Rows.Add(10); sRcLots[10] = new RcLot { Census = src }; OnLot = 2; SgPageInEnd(K(10, 3), -8);   // the worker holds its file: refused by native, tried again
            Ok(sSgPartial.Count == 0 && !SgHold(10) && SgOut().Count == 1 && SgOutReason(10) == "page-in failed rc=-8", "worker busy: still out, no hold");
            PageInAfter = 1; sSgT0 = 0; Ok(SgRetry(false, new List<ulong>()) == 1 && SgOut().Count == 0, "worker busy: the save retry gets it in");
            sSgOff = true; SgPageInEnd(K(10, 3), -99); Ok(sSgPartial.Count == 0, "guard off: no partial mark"); sSgOff = false; OnLot = 0;
            SgBegin(); Ok(SgOutReason(10) == "page-in not started", "the reason is of this save");
            // travel / town move, ceiling reached: deferred lots load beside what stands there; not a paged, household-born, Lot-less or half loaded one
            for (int i = 0; i < 3; i++)
            {
                Reset(); PageInAfter = 1000; foreach (ulong v in Us(10, 11, 12, 13, 14)) Rows.Add(v); Def.AddRange(Us(10, 12, 13, 14)); sCbHhBorn[12] = true; LotManager.None = 13; sSgPartial[14] = 1;
                sSgMove = i == 1; sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryTravelMs - 500; How.Clear(); paged.Clear();
                int got = SgRetry(i == 0, paged);
                Ok(i == 2 ? got == 0 && !How.Exists(h => h.StartsWith("last")) : got == 1 && string.Join(",", How.ToArray()) == "last10" && paged.Contains(10) && Rows.Count == 4 && sSgLastTry == 0, "last try " + i + ": " + string.Join(",", How.ToArray()));
                sCbHhBorn.Clear(); LotManager.None = 0; sSgMove = false;
            }
            // docs/1061: two refused saves, then a separate save; a background save does not count
            Reset(); SgShortReset(); Instantiator.kCloudedSaveRefuseShort = false; PageInAfter = 1000; Rows.Add(10); Def.Add(10);
            CloudedSaveGuardCore.Separate = true; SgTarget("a.sims3", true);
            BeginTry(); Ok(SgKeepsOld(), "save as: a lot that fails for the first time keeps the old file");
            SgOutForget(10); SgTarget("new.sims3", false);
            foreach (string sk in new string[] { "save", CloudedSaveGuardCore.kBackground })
            { BeginTry(); bool no = SgOutRefuse(SgOut(), true, sk); Ok(no && !sSgKeepOut.Contains(10) && !CloudedSaveGuardCore.GoneTold(true, no), "new name: refused, never empty, no old-file text: " + sk); }
            Ok(CloudedSaveGuardCore.GoneTold(true, false) && !CloudedSaveGuardCore.GoneTold(true, true), "gone text: only a write that goes ahead");
            Ok(!CloudedSaveGuardCore.WorldChange(false, null) && CloudedSaveGuardCore.WorldChange(true, null) && CloudedSaveGuardCore.WorldChange(false, "x"), "world change: travelling or moving, not a stay on a travel world");
            SgOutForget(10); SgTarget("a.sims3", true);
            BeginTry(); Ok(SgOutRefuse(SgOut(), false, "save"), "separate: first save refused");
            BeginTry(); Ok(SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kBackground), "separate: a background save is refused");
            BeginTry(); Ok(SgOutRefuse(SgOut(), false, "save"), "separate: second save refused");
            BeginTry(); Ok(SgOutRefuse(SgOut(), false, "save"), "separate: third save stays refused while the lot would be empty");
            Ok(SgKeepsOld(), "save as: a lot that made a save refuse keeps the old file"); SgTarget("b.sims3", false); SgTarget("a.sims3", true);
            SaveRun.SepBegin(7); Ok(SaveRun.SepKeepOld(7) && !SaveRun.SepKeepOld(8), "save as: only the save of this task is marked");
            SaveRun j = new SaveRun(); j.SepJoin(8); Ok(!j.sSgKeepOld, "separate: another task's save takes nothing"); j.SepJoin(7); Ok(j.sSgKeepOld && SaveRun.SepTake(7) == j && SaveRun.SepTake(7) == null, "separate: the save's own run is handed over once");
            SgTarget("a.sims3", true); BeginTry(); Ok(SgOutRefuse(SgOut(), false, "save"), "separate: the first save stays refused");
            CloudedSaveGuardCore.Separate = false; Rows.Clear(); Ok(!SgKeepsOld(), "save as: no lot out, EA goes on");
            foreach (string text in new string[] { CloudedSaveGuardCore.kBusyNotice, CloudedSaveGuardCore.SepOutNotice("Lot"), CloudedSaveGuardCore.OutNotice("Lot") })
            {
                Ok(CloudedSaveGuardCore.ForKind(CloudedSaveGuardCore.kGame, text) == text, "a normal save keeps its text");
                string forced = CloudedSaveGuardCore.ForKind(CloudedSaveGuardCore.kForced, text);
                Ok(!forced.Contains("last save") && forced.Contains("may already be deleted"), "a forced save does not say the last save is unchanged");
            }
            Ok(CloudedSaveGuardCore.SepName("Town.sims3", n => false) == "Town - separate", "separate: new name");
            Ok(CloudedSaveGuardCore.SepName("Town", n => n == "Town - separate") == "Town - separate 2", "separate: a name that exists is skipped");
            Ok(CloudedSaveGuardCore.SepName("Town", n => true) == null && CloudedSaveGuardCore.SepName("", n => false) == null, "separate: no free name, no save");
            // sec. 233: a deferred lot that can never be read: every save tries it and is refused; written empty never
            Reset(); SgShortReset(); Instantiator.kCloudedSaveRefuseShort = false; PageInAfter = 1000; Rows.Add(10); Def.Add(10); paged.Clear();
            SgBegin(); Ok(SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kBackground) && sSgOutAsked.Count == 0, "out: a background save asks nobody");
            SgBegin(); sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs - 500; How.Clear();
            Ok(SgRetry(false, paged) == 0 && How.Count == 0 && SgOutRefuse(SgOut(), false, "save"), "out: first save refused, no last try");
            Ok(sSgOutAsked.Count == 0, "out: a lot no retry reached is not counted as asked");
            sCarryRedo = true; BeginTry(); Ok(SgOutRefuse(SgOut(), false, "save"), "out: the retry of the same save is refused"); sCarryRedo = false;
            BeginTry(); LotManager.None = 10; sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs - 500; How.Clear();
            Ok(SgRetry(false, paged) == 0 && SgOut().Count == 1 && !SgOutRefuse(SgOut(), false, "save") && sSgKeepOut.Count == 1, "out: still not readable after the retry, the next save is allowed, after a copy");
            Notices.Clear(); Order.Clear(); CloudedIc.Armed = 0; BeginTry(); Ok(!SgOutRefuse(SgOut(), false, "save") && NotOver("save") && SgOutRefuse(SgOut(), false, "save") == false && NotOver("save") && sSgOutKept.Count == 0, "out: no copy and no setting aside, not written over at every try");
            CloudedIc.Armed = 1; CloudedIc.KeepRes = -1; BeginTry(); Ok(!SgOutRefuse(SgOut(), false, "save") && SgKeepWrite(false, "save", delegate { return 11u; }) == 11 && sSgOutKept.Count == 0, "out: the copy fails, stays refused");
            CloudedIc.KeepRes = 1; Order.Clear(); BeginTry(); Ok(!SgOutRefuse(SgOut(), false, "save") && SgKeepWrite(false, "save", W0) == 0 && Did() == "carry12,write,carry13,notice" && sSgOutKept.Count == 1, "out: copied, warned, written");
            Order.Clear(); BeginTry(); Ok(!SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kBackground) && SgKeepWrite(false, CloudedSaveGuardCore.kBackground, W0) == 0 && Did() == "write", "out: later saves do not warn again, no new copy; autosave after the question goes on");
            BeginTry(); Ok(SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kHold), "out: a save refusal does not let a trip go"); BeginTry(); Ok(!SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kHold) && !SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kMove), "out: trip held once, then goes, the town move too");
            SgPageInEnd(K(10, 3), 0); Ok(sSgOutAsked.Count == 0 && sSgOutHeld.Count == 0 && sSgOutKept.Count == 0, "out: a load in between resets"); BeginTry(); Ok(SgOutRefuse(SgOut(), false, "save"), "out: and asks anew");
            BeginTry(); sSpiFlight = 10; Ok(SgOutRefuse(SgOut(), false, "save"), "out: still loading is never let go"); sSpiFlight = 0; LotManager.None = 0; CloudedIc.Armed = CloudedIc.KeepRes = 1;
            Rows.Add(11); BeginTry(); Ok(SgOutRefuse(SgOut(), false, "save") && sSgOutAsked.Count == 2, "out: another lot gets its own refusal");
            sCarryRedo = true; BeginTry(); Ok(SgOutRefuse(SgOut(), false, "save"), "out: the redo of the save that asked is refused again, not let go"); sCarryRedo = false;
            BeginTry(); Ok(!SgOutRefuse(SgOut(), false, "save"), "out: then both go"); Rows.Remove(11);
            // a background save refused for a tried lot asks nobody: the next player save still asks (refused), the one after lets it go
            Rows.Add(12); BeginTry(); Ok(SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kBackground) && !sSgOutAsked.ContainsKey(12), "out: a background save refused for a tried lot asks nobody");
            BeginTry(); Ok(SgOutRefuse(SgOut(), false, "save") && sSgOutAsked.ContainsKey(12), "out: so the next player save asks"); BeginTry(); Ok(!SgOutRefuse(SgOut(), false, "save"), "out: and the one after lets it go"); Rows.Remove(12);
            SgBegin(); sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs - 500; How.Clear();
            Ok(SgRetry(false, paged) == 1 && string.Join(",", How.ToArray()) == "last10" && paged.Contains(10) && !SgOutRefuse(SgOut(), false, "save") && sSgOutAsked.Count == 0, "out: the last try brings it in");
            Rows.Add(10); BeginTry(); Ok(SgOutRefuse(SgOut(), false, "save") && !SgOutAsked(SgOut()), "out: out again starts anew");
            SgShortReset(); Ok(sSgOutAsked.Count == 0, "out: world quit clears");
            sSgNoPageIn = true; foreach (string o in new[] { "travel save", CloudedSaveGuardCore.kHold, CloudedSaveGuardCore.kMove, CloudedSaveGuardCore.kBackground }) { Ok(SgNoPageInTake(o, "Repro-x") == null && sSgNoPageIn, "no page-in: not for " + o); }
            SgShortReset(); Reset(); Rows.Add(10); Def.Add(10); Ok(!SgSampleRefuses(), "sample: an NPC lot out is written");
            Exempt.Add(10); Ok(SgSampleRefuses(), "sample: a household or unknown-scope lot out refuses"); Exempt.Clear();
            sSgPartial[11] = 1; Ok(SgSampleRefuses(), "sample: a half loaded lot refuses"); sSgPartial.Clear();
            sSgNoScript[11] = "t"; Ok(SgSampleRefuses(), "sample: a lot without scripts refuses"); sSgNoScript.Clear();
            sSgOff = true; Ok(SgSampleRefuses(), "sample: guard off refuses"); sSgOff = false;
            // the sample write itself: the name, every refusal, and the line only for a written file
            SgWriteFn sw = delegate { Order.Add("write"); return 0; };
            foreach (string name in new string[] { null, "", "Town.sims3", "repro-x.sims3", "My Repro-x.sims3" })
            {
                Order.Clear(); Diag.Clear();
                Ok(SgSampleWrite(false, "save", name, sw) == 11 && !Order.Contains("write") && !Diag.Exists(l => l.Contains("TEST SAMPLE")) && Diag.Exists(l => l.Contains("refused") && l.Contains("Repro-*")), "sample write: name refused: " + name);
            }
            Order.Clear(); Diag.Clear(); Ok(SgSampleWrite(false, "save", "Repro-x.sims3", sw) == 0 && Order.Contains("write") && Diag.Exists(l => l.Contains("TEST SAMPLE") && l.EndsWith(" kind=save out=1")), "sample write: a Repro- name is written and logged");
            Exempt.Add(10); Order.Clear(); Diag.Clear(); Ok(SgSampleWrite(false, "save", "Repro-x.sims3", sw) == 11 && !Order.Contains("write") && !Diag.Exists(l => l.Contains("TEST SAMPLE")) && Diag.Exists(l => l.Contains("household or unknown-scope")), "sample write: household lot out refuses with its reason"); Exempt.Clear();
            UrnLost = true; Order.Clear(); Diag.Clear(); Ok(SgSampleWrite(false, "save", "Repro-x.sims3", sw) == 11 && !Order.Contains("write") && Diag.Exists(l => l.Contains("lost urn")), "sample write: urn refusal kept"); UrnLost = false;
            Order.Clear(); Diag.Clear(); Ok(SgSampleWrite(false, "save", "Repro-x.sims3", delegate { return 11; }) == 11 && !Diag.Exists(l => l.Contains("TEST SAMPLE")) && Diag.Exists(l => l.Contains("write=11")), "sample write: a failed write is not a sample");
            Reset(); Order.Clear(); Diag.Clear(); sSgNoPageIn = true;
            Ok(SgNoPageInTake("save", "Repro-x") == "Repro-x" && !sSgNoPageIn && SgNoPageInTake("save", "Repro-x") == null, "no page-in: one save only");
            sSgNoPageIn = true; Ok(SgNoPageInTake("save", null) == "", "no page-in: an unknown name is no name");
            sSgNoPageIn = true; SgShortReset(); Ok(!sSgNoPageIn, "no page-in: world quit clears");
            SgBegin(); Ok(SgOutRefuse(null, false, "save"), "out: unknown count refused"); SgBegin(); Ok(SgOutRefuse(null, false, "save") && !SgOutRefuse(null, true, "travel"), "out: unknown count, next save refused too");
            // sec. 233: a lot that is in without its saved scripts (its row has ended): named once, never loaded again. Review F4: the player's
            // save is refused once and told why, then every save goes on after a notice and a full copy; trips and the hold never wait for it
            SgShortReset(); Rows.Clear(); Def.Clear(); How.Clear(); Log.Clear(); SgBegin(); Ok(!SgOutRefuse(SgOut(), false, "save"), "no scripts: nothing yet");
            SgNoScript(12, "t"); Ok(Logged("ERROR lot=0x000000000000000C has objects without their saved scripts (t)"), "no scripts: named"); Log.Clear(); SgNoScript(12, "u"); Ok(Log.Count == 0, "no scripts: named once");
            Ok(SgHold(12) && SgRetryLeft() == 0 && SgOutReason(12) == "no saved scripts, t", "no scripts: no second load: " + SgOutReason(12));
            SgBegin(); Ok(SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kBackground) && sSgNoScriptAsked.Count == 0, "no scripts: a background save before the question is refused, asks nobody");
            Ok(!SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kHold) && sSgKeepNoScript.Count == 1 && sSgNoScriptAsked.Count == 0, "no scripts: the travel hold never waits for it");
            Ok(!SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kMove) && sSgKeepNoScript.Count == 1, "no scripts: a town move that can be stopped goes on");
            { SgBegin(); List<ulong> o = SgOut(); Ok(SgOutRefuse(o, false, "save") && o.Count == 1 && o[0] == 12 && sSgKeepNoScript.Count == 0, "no scripts: the first save is refused, the lot is named, the player is told"); }
            sCarryRedo = true; SgBegin(); Ok(SgOutRefuse(SgOut(), false, "save"), "no scripts: the retry of the same save is refused, told once"); sCarryRedo = false;
            Notices.Clear(); Order.Clear(); CloudedIc.Armed = CloudedIc.KeepRes = 1; sSgKeepShort.Clear();
            SgBegin(); Ok(!SgOutRefuse(SgOut(), false, "save") && sSgKeepNoScript.Count == 1, "no scripts: the next save goes on");
            Ok(SgKeepWrite(false, "save", W0) == 0 && Did() == "carry12,notice,write,carry13" && Notices.Count == 1 && Notices[0].StartsWith("Saving the town as it is: 1 lot in this town has objects without their saved scripts. A full copy")
                && Logged("full copy before the write kind=save short=0 no-scripts=1: copied"), "no scripts: told, copied, then written");
            SgBegin(); Ok(!SgOutRefuse(SgOut(), false, "save") && SgKeepWrite(false, "save", W0) == 0 && Did() == "write" && !SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kBackground), "no scripts: copied once; a background save after the question goes on");
            Ok(!SgOutRefuse(SgOut(), true, "travel"), "no scripts: a travel save goes on");
            Rows.Add(12); Def.Add(12); { List<ulong> o = SgOut(); Ok(!SgOutRefuse(o, false, "save") && o.Count == 1, "no scripts: a lot that is out is counted once, by the no-scripts rule"); }
            Rows.Add(13); Def.Add(13); SgBegin(); Ok(SgOutRefuse(SgOut(), false, "save") && SgOutRefuse(SgOut(), false, "save"), "no scripts: another lot that is out is still refused"); Rows.Clear(); Def.Clear();
            SgShortReset(); Ok(sSgNoScript.Count == 0 && sSgNoScriptAsked.Count == 0 && sSgNoScriptKept.Count == 0 && !SgOutRefuse(SgOut(), false, "save"), "no scripts: world quit clears");
            // a trip with the lot: no hold, then the travel save copies (it writes the working copy the next save after the trip writes)
            SgNoScript(12, "t"); SgBegin(); Order.Clear(); Ok(!SgOutRefuse(SgOut(), false, CloudedSaveGuardCore.kHold) && SgKeepWrite(false, CloudedSaveGuardCore.kHold, W0) == 0 && Did() == "write", "no scripts: the hold writes nothing, copies nothing");
            Ok(!SgOutRefuse(SgOut(), true, "travel save") && SgKeepWrite(true, "travel save", W0) == 0 && Did() == "carry12,notice,write,carry13" && Logged("kind=travel save travel short=0 no-scripts=1: copied"), "no scripts: the trip goes on after a full copy");
            SgShortReset(); Notices.Clear();
            SgShortReset(); Def.Clear(); Instantiator.kCloudedSaveRefuseShort = false;
            // town move: long retry, never refused; background save: refused, the question stays open
            Reset(); Rows.Add(10); PageInAfter = 1; sSgMove = true; sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs - 500; How.Clear();
            Ok(SgRetry(false, new List<ulong>()) == 1, "town move: the retry of a travel save"); sSgMove = false;
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; SgJudge(K(10, 3), src, null, 0);
            Ok(!SgRefuse(false, CloudedSaveGuardCore.kMove) && SgRefuse(false, CloudedSaveGuardCore.kBackground), "town move written, background save refused");
            SgBegin(); Ok(SgRefuse(false, "save"), "the player's save is still asked"); SgBegin(); Ok(!SgRefuse(false, "save"), "asked once");
            Ok(SgSaveKind() == "save" && SaveWhenModalExits() == CloudedSaveGuardCore.kForced, "kind by the call stack");
            // objects beside the page
            Reset(); Live = Ls(L(20, "Stone")); SgBesideNote(10); Live = new List<string>(src); Live.Add(L(20, "Stone")); SgJudge(K(10, 3), src, null, 0);
            Ok(sSgShort.Count == 0 && !Logged("doubled"), "beside: all there");
            Live = new List<string>(src); Live.Add(L(30, "A")); SgJudge(K(10, 3), src, null, 0);
            Ok(sSgShort.Count == 1 && Logged("doubled=1 beside=1 first " + L(30, "A")) && SgRefuse(false, "save") && Logged("beside-lost=1"), "beside: lost and doubled");
            Reset(); Live = Ls(L(20, "Stone")); SgBesideNote(10); Live = new List<string>(src); Live.Add(L(20, "Stone")); Live.Add(L(31, "A")); Fruit.Add(31); SgJudge(K(10, 3), src, null, 0);
            Ok(!Logged("doubled"), "beside: a plant's new fruit is not doubled"); Fruit.Clear();
            Reset(); Live = Ls(L(20, "Stone"), L(21, "Rock")); SgBesideNote(10); Live = new List<string>(src); Live.Add(L(21, "Rock")); SgJudge(K(10, 3), src, null, 0);
            Live = Ls(L(1, "A"), L(2, "B"), L(3, "C"), L(20, "Stone")); Ok(!SgRefuse(false, "save"), "beside: what left later never refuses");
            Reset(); Live = Ls(L(20, "Stone")); SgBesideNote(10); Live = Ls(L(1, "A"), L(20, "Stone")); SgJudge(K(10, 3), src, null, 0); Ok(sSgShort.Count == 1, "beside there, page short");
            Reset(); Live = Ls(L(20, "Stone")); SgBesideNote(10); SgPageInEnd(K(10, 3), -7); Live = src; SgJudge(K(10, 3), src, null, 0); Ok(sSgShort.Count == 0, "beside: a refused try's note is dropped");
            Live = Ls(L(20, "Stone")); SgBesideNote(10); Live = src; sSaveBarrier = false; SgJudge(K(10, 3), src, null, 0); Ok(sSgShort.Count == 0, "beside: a save's note is not used in play");
            sSaveBarrier = true; SgBegin(); SgJudge(K(10, 3), src, null, 0); Ok(sSgShort.Count == 0, "beside: not the last save's note");
            Reset(); sSaveBarrier = false; Live = Ls(L(20, "Stone")); SgBesideNote(10); sSaveBarrier = true; Live = src; SgJudge(K(10, 3), src, null, 0); Ok(sSgShort.Count == 0, "beside: not noted in play");
            Reset(); CbCheck rf = K(10, 3); rf.Flags = CloudedCore.kFlagRefill; SgJudge(rf, src, null, 0); Ok(sSgShort.Count == 0, "refill");
            // a first load nobody can judge by id is named with its counts, never refused
            const string nj = "save-guard: not judged by id lot=0x000000000000000A found=";
            Ok(Unjudged() == nj + OnLot + " stored=3 row=refill", "refill without CbFinish's state is named");
            SgJudge(rf, null, new CbLotState { Count = OnLot + 7 }, 0); Ok(Unjudged() == nj + (OnLot + 7) + " stored=3 row=refill" && !SgRefuse(false, "save"), "refill is named with CbFinish's count");
            LineThrows = true; SgJudge(rf, null, null, 0); LineThrows = false; Ok(Unjudged() == "" && Logged("refill lot=0x000000000000000A threw"), "refill: a throw stays inside");
            sSgOff = true; SgJudge(rf, null, null, 0); Ok(Unjudged() == "", "guard off names nothing");
            Reset(); CbCheck cn = K(10, 3); Count = 3; SgJudge(cn, null, null, 0); Ok(Unjudged() == "" && sSgShort.Count == 0, "the same classes as often: whole");
            Count = 4; SgJudge(cn, null, null, 0); Ok(Unjudged() == nj + "4 stored=3 row=born" && !SgRefuse(false, "save"), "an extra object can hide a lost one");
            Count = 3; Classes = 2; cn.Defer = true; SgJudge(cn, null, null, 0); Ok(Unjudged() == nj + "3 stored=3 row=deferred" && !SgRefuse(false, "save"), "another class can hide a lost object");
            Count = 2; SgJudge(cn, null, null, 0); Ok(Unjudged() == "" && sSgShort.Count == 1, "fewer is short, not unjudged");
            // I-1213-10: native's count differed too: bad mark, one full copy before the next write, soft notice, never refused
            int copyWas = CloudedIc.CopyNow; string nameWas = sSgName; Reset(); SgShortReset(); CbCheck un = K(10, 3); Count = 4; SgJudge(un, null, null, 0); Ok(sSgUnsure.Count == 0, "unsure: a native count that is in asks nothing");
            un.Rc = -21; CloudedIc.Marks.Clear(); SgJudge(un, null, null, 0); Ok(CloudedIc.Marks.Contains("+10") && sSgShort.Count == 0 && !SgRefuse(false, "save"), "unsure: marked bad, not short, not refused");
            sSgName = "town"; CloudedIc.Copies = 0; CloudedIc.CopyNow = -1; Notices.Clear(); Order.Clear(); Ok(SgKeepWrite(false, "save", W0) == 0 && Did() == "notice,write" && Notices[0].Contains("No copy"), "unsure: a failed copy still writes and warns");
            SgUnsureWritten(); Notices.Clear(); Order.Clear(); CloudedIc.CopyNow = 1; Ok(SgKeepWrite(false, "save", W0) == 0 && Did() == "write" && CloudedIc.Copies == 1, "unsure: not taken again from the written file, told once");
            SgShortReset(); un = K(10, 3); un.Rc = -21; Count = 4; SgJudge(un, null, null, 0); CloudedIc.Copies = 2; Notices.Clear(); Order.Clear(); Ok(SgKeepWrite(false, "save", W0) == 0 && Did() == "notice,write" && Notices[0].Contains("full copy"), "unsure: copy before the write");
            SgJudge(un, null, null, 0); Notices.Clear(); Order.Clear(); Ok(SgKeepWrite(false, "save", W0) == 0 && Did() == "write" && CloudedIc.Copies == 3, "unsure: one copy a save name");
            sSgName = "other"; Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 4 && CloudedIc.From == "other.sims3", "unsure: Save As over another file copies it too"); sSgName = "town";
            Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 4, "unsure: a copied name is kept");
            // what is copied, when, and how often: the save of this name, else the loaded one; never in a hold; once per lot
            string fileWas = Sims3.Gameplay.GameStates.LoadFileName; Sims3.Gameplay.GameStates.LoadFileName = "Loaded.sims3";
            Unsure(10); Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 1 && CloudedIc.From == "town.sims3", "unsure: the save of this name is copied");
            Unsure(10); sSgName = ""; Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 1 && CloudedIc.From == "Loaded.sims3", "unsure: no name yet, the loaded save is copied");
            Unsure(10); Ok(SgKeepWrite(true, "travel save", W0) == 0 && CloudedIc.Copies == 1 && CloudedIc.From == "Loaded.sims3", "unsure: a trip copies the save it left from");
            Unsure(10); CloudedIc.CopyNow = 2; Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 2 && CloudedIc.CopiedFrom == "Loaded.sims3" && Did() == "write", "unsure: no file of the new name, the loaded save is asked; nothing there is no failure");
            Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 2, "unsure: nothing to copy is asked once");
            Unsure(10); Ok(SgKeepWrite(false, CloudedSaveGuardCore.kHold, W0) == 0 && CloudedIc.Copies == 0 && Did() == "write", "unsure: a hold copies nothing");
            LiveCb = false; SgKeepWrite(false, "save", W0); Ok(CloudedIc.Copies == 0, "unsure: clouding not live, no copy"); LiveCb = true;
            Unsure(10); CloudedIc.FromOk = -1; Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 0 && Did() == "notice,write" && Notices[0].Contains("No copy"), "unsure: a native that does not take the name copies nothing"); CloudedIc.FromOk = 1;
            Unsure(10); CloudedIc.FromThrows = true; Ok(SgKeepWrite(false, "save", W0) == 0 && Did() == "notice,write", "unsure: a throwing copy never stops the save"); CloudedIc.FromThrows = false;
            Unsure(10); sSgName = ""; Sims3.Gameplay.GameStates.LoadFileName = ""; Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 0, "unsure: no name known, the native is not asked"); Sims3.Gameplay.GameStates.LoadFileName = "Loaded.sims3";
            Unsure(10); SgUnsure(11); Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 1 && SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 1, "unsure: one copy serves every lot of it");
            Unsure(10); CloudedIc.CopyNow = -1; SgKeepWrite(false, "save", W0); SgUnsure(11); Order.Clear(); Ok(SgKeepWrite(false, "save", W0) == 0 && Did() == "notice,write", "unsure: a lot that came after a told failure is told");
            // disk full: copy and EA's write both fail, so the next save copies again; after a write that worked, never again
            Unsure(10); CloudedIc.CopyNow = -1; SgKeepWrite(false, "save", W0); CloudedIc.CopyNow = 1; Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 2, "unsure: a failed copy with no write is taken at the next save");
            Unsure(10); CloudedIc.CopyNow = -1; SgKeepWrite(false, "save", W0); SgUnsureWritten(); CloudedIc.CopyNow = 1; Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 1, "unsure: a written file is not copied over the good copy");
            // that failed name is no copy: Save As still asks for the loaded save, and fails as loudly
            Order.Clear(); sSgName = "other"; CloudedIc.CopyNow = 2; Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Copies == 3 && CloudedIc.CopiedFrom == "Loaded.sims3", "unsure: a failed copy does not stand in for the loaded save");
            Unsure(10); sSgUnsure.Clear(); SgNoScript(10, "t"); Live = src; CbCheck pr = K(10, 3); pr.Rc = -21; SgJudge(pr, src, null, 0); Ok(sSgUnsure.Count == 0 && sSgShort.Count == 0, "unsure: a load proven whole by id is not unsure");
            Reset(); Sims3.Gameplay.GameStates.LoadFileName = fileWas;
            SgShortReset(); Ok(sSgUnsure.Count == 0, "unsure: forgotten at world quit"); CloudedIc.CopyNow = copyWas; sSgName = nameWas;
            Ceilings(src);
            Reset(); SgJudge(K(10, 3), src, null, 0); sSgOff = true; Ok(!SgRefuse(false, "save"), "guard off");
            // a check still waiting at the write is judged there, once
            Reset(); sRcLots[10] = new RcLot { Census = src }; sCbChecks.Add(K(10, 3));
            Ok(SgRefuse(false, "save") && sSgShort.Count == 1 && SgRefuse(false, "save") && sSgShort.Count == 1, "waiting check");
            Reset(); sRcLots[10] = new RcLot { Census = src }; Live = src; sCbChecks.Add(K(10, 3)); Ok(!SgRefuse(false, "save"), "waiting check, whole lot");
            // unreadable
            Reset(); Throws = true; SgJudge(K(10, 3), src, null, 0); Ok(SgRefuse(false, "save") && Logged("unreadable"), "unreadable is refused");
            Throws = false; Live = src; Ok(!SgRefuse(false, "save"), "readable and whole again");
            // born row: the mark is the source only with the row's census, else the count
            Reset(); sCbMarkIds[10] = Us(1, 2, 3); sCbMarkClasses[10] = Ls("A", "B", "C");
            k = K(10, 3); k.C = CloudedCore.ClassCensus(Ls("A", "B", "C")); Live = Ls(L(1, "A"), L(2, "B")); Count = 5;
            SgJudge(k, null, null, 0); Ok(SgRefuse(false, "save") && Logged("lost=1"), "born row by its mark");
            SgShortReset(); k.C++; SgJudge(k, null, null, 0); Ok(!SgRefuse(false, "save"), "another source's mark is not used");
            Count = 2; SgJudge(k, null, null, 0); Ok(SgRefuse(false, "save") && Logged("objects=2 source=3"), "deferred lot by count");
            {   // docs/370 §232: a save-load deferred lot (no source list) is judged by the plain count. A spawned bird over the lot
                // (global manager, never in the lot's list) took one off that count: "objects=98 source=99", a loss that was none.
                Dictionary<ulong, bool> sp = new Dictionary<ulong, bool>(); sp[0xB1UL] = true;
                int c, w, o;
                CloudedCore.SpawnOutParts(Us(1, 2, 0xB1UL), sp, new Dictionary<ulong, int>(), Us(0xB1UL), Us(0xB1UL), out c, out w, out o);
                Reset(); k = K(10, 99); k.Defer = true; Count = 99 - c; SgJudge(k, null, null, 0);
                Ok(!SgRefuse(false, "save") && !Logged("objects=98 source=99"), "deferred lot, a spawned bird outside the lot's list: whole, the save is not refused");
                // the same bird and one list object really gone: still a loss
                CloudedCore.SpawnOutParts(Us(1, 0xB1UL), sp, new Dictionary<ulong, int>(), Us(0xB1UL), Us(0xB1UL), out c, out w, out o);
                Reset(); k = K(10, 99); k.Defer = true; Count = 98 - c; SgJudge(k, null, null, 0);
                Ok(SgRefuse(false, "save") && Logged("objects=98 source=99"), "deferred lot, a lost object beside a spawned bird: refused");
            }
            // a check still waiting gets CbFinish's corrections; CbFinish's own state already has them
            for (int i = 0; i < 3; i++)
            {
                Reset(); Count = 2; if (i == 0) Delta = 1; else if (i == 1) TreeN = 1; else LeftN = 1;
                sCbChecks.Add(K(10, 3)); Ok(!SgRefuse(false, "save") && (i != 0 || Delta == 1), "waiting check: correction " + i + " counts, the pass delta stays for CbFinish");
            }
            Reset(); Delta = 1; SgJudge(K(10, 3), null, new CbLotState { Count = 2 }, 0); Ok(sSgShort.Count == 1, "CbFinish's state is not corrected again");
            // a reloaded re-cloud row
            SgShortReset(); Count = 5; sSgSaved = new Dictionary<ulong, List<string>>(); sSgSaved[10] = src; SgJudge(k, null, null, 0); Ok(sSgShort.Count == 1, "saved census of a re-cloud row");
            Reset(); k = K(10, 3); Count = 3; Live = Ls(L(1, "A"), L(2, "B"), L(9, "X")); sSgSaved = new Dictionary<ulong, List<string>>(); sSgSaved[10] = src; SgJudge(k, null, null, 0);
            Ok(SgRefuse(false, "save") && Logged("lot=0x000000000000000A lost=1 source=3 first " + L(3, "C")), "saved census of a re-cloud row: the count is right, the lost object is found by id");
            // world quit: the last save's census of a re-cloud row is another save's after the next load (false "lost")
            Reset(); k = K(10, 3); Count = 3; Live = Ls(L(1, "A"), L(2, "B"), L(9, "X")); sSgSaved = new Dictionary<ulong, List<string>>(); sSgSaved[10] = src;
            SgShortReset(); SgJudge(k, null, null, 0); Ok(sSgSaved == null && sSgShort.Count == 0 && !SgRefuse(false, "save"), "world quit drops the last save's census");
            // kept set pieces: counted once
            Reset(); sCbKept[10] = new List<ObjectGuid> { new ObjectGuid(5), new ObjectGuid(6), new ObjectGuid(7), new ObjectGuid(8) };
            Kept[5] = new Sims3.Gameplay.Objects.Decorations.Mimics.MovieSetPiece(); Kept[6] = new Sims3.Gameplay.Objects.Decorations.Mimics.Other();
            Kept[7] = new Sims3.Gameplay.Objects.Decorations.Mimics.MovieSetPiece { HasBeenDestroyed = true };
            SgJudge(K(10, 3), null, new CbLotState { Count = 2 }, 0); Ok(sSgShort.Count == 0, "kept set piece counts");
            SgJudge(K(10, 4), null, new CbLotState { Count = 2 }, 0); Ok(sSgShort.Count == 1, "only live set pieces count");
            SgShortReset(); SgJudge(K(10, 3), null, new CbLotState { Count = 2 }, 1); Ok(sSgShort.Count == 1, "paired set piece is in the count already");
            // EA's own removals
            Reset(); Live = Ls(L(1, "A"), L(2, "B")); Merged.Add(3); SgJudge(K(10, 3), src, null, 0); Ok(sSgShort.Count == 0, "merged tree");
            Merged.Clear(); Drop.Add(3); SgJudge(K(10, 3), src, null, 0); Ok(sSgShort.Count == 0, "station piece");
            StationNull = true; SgJudge(K(10, 3), src, null, 0); Ok(sSgShort.Count == 1, "station rule refused");
            // boat objects of a port
            Reset(); Sail = new Dictionary<ulong, bool>(); Sail[3] = true; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); Ok(sSgShort.Count == 0, "kept boat object");
            // refuse once
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; SgJudge(K(10, 3), src, null, 0);
            Ok(SgRefuse(false, "save"), "once: refused"); sCarryRedo = true; SgBegin(); Ok(SgRefuse(false, "save"), "once: the redo of the same save too");
            sCarryRedo = false; Log.Clear();
            for (int i = 0; i < 2; i++) { SgBegin(); int c0 = sC[9333]; Ok(!SgRefuse(false, "save") && sC[9333] == c0 + 1 && Log.Count == i + 1 && Logged("not refused: written as it is"), "once: later save " + i + " writes, logs and counts"); }
            // the asked lot pages in whole: entry dropped with a line, a new loss is asked again
            Log.Clear(); Live = src; SgJudge(K(10, 3), src, null, 0); Ok(sSgShort.Count == 0 && Logged("paged in whole"), "once: healthy page-in after the question");
            Live = new List<string>(); SgJudge(K(10, 3), src, null, 0); SgBegin(); Ok(SgRefuse(false, "save"), "once: a new loss is asked again");
            // objects back, then lost again
            Live = src; SgBegin(); Ok(!SgRefuse(false, "save") && sSgShort.Count == 0, "once: objects back");
            Live = new List<string>(); SgJudge(K(10, 3), src, null, 0); SgBegin(); Ok(SgRefuse(false, "save"), "once: lost again after they were back is asked again");
            // lost, re-clouded with the loss, paged in equal: the loss was never asked, so the save still asks
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgJudge(K(10, 2), new List<string>(Live), null, 0);
            Ok(sSgShort.Count == 1 && !Logged("paged in whole") && SgRefuse(false, "save"), "once: an equal page-in does not hide an unasked loss");
            // a newer loss replaces the old entry
            Live = Ls(L(1, "A")); SgJudge(K(10, 2), Ls(L(1, "A"), L(2, "B")), null, 0); Ok(sSgShort.Count == 1 && sSgShort[0].Source.Count == 2, "newest verdict replaces the old one");
            SgShortReset(); SgJudge(K(10, 3), src, null, 0); SgBegin(); Ok(SgRefuse(false, "save"), "once: a world quit forgets who was asked");
            Reset(); Instantiator.kCloudedSaveRefuseShort = false;
            Exempt.Add(10); SgJudge(K(10, 3), src, null, 0); Ok(SgRefuse(false, "save"), "once: a household lot is refused once (review F6: checked, not only logged)"); SgBegin(); Exempt.Clear(); Ok(!SgRefuse(false, "save"), "once: that lot, asked as household, is written at the next save");
            // load line
            Reset(); SgLoadLine(); Ok(Log.Count == 1 && Logged("kCloudedSaveRefuseShort=1 "), "only the setting when save-complete is on");
            Log.Clear(); Instantiator.kCloudedSaveRefuseShort = false; SgLoadLine(); Ok(Logged("kCloudedSaveRefuseShort=0 "), "setting off is logged too");
            Ok(Logged(" kCloudedNoEmptyLot=0 complete=1"), "the no-empty-lot switch and the result are logged");
            Complete = false; SgLoadLine(); Ok(Logged("ERROR kCloudedSaveComplete is OFF"), "load line when off");
            Log.Clear(); On = false; SgLoadLine(); Ok(Log.Count == 0, "no load line without clouding");
            Ok(SgOp("saveguard-keepout:0x000000000000000A").Contains("keepout armed") && sKoLot == 10 && SgOp("saveguard-on").Length > 0 && sKoLot == 0, "keepout: armed, then cleared");
            Ok(SgOp("saveguard-off").Contains("off=1") && SgOp("saveguard-fail").Contains("fail=1") && SgOp("saveguard-on").Contains("off=0 fail=0") && SgOp("x").Contains("unknown"), "ops");
        }

        // CbPageIn's order on the model: the native load, the judgement, native's Done (the row ends on 0 / -21 only), the mark, the backoff.
        // stored = the page; native skips what stands there when it can (ClBesideSkip), else a second load doubles it
        static int PageIn(List<string> stored, params int[] loaded)
        {
            CbCheck k = K(10, stored.Count); k.Why = "must-load";
            if (SgHold(10) || SgWait(10)) return 1;
            foreach (int i in loaded) if (!CloudedIc.Skip || !Live.Contains(stored[i])) Live.Add(stored[i]);
            OnLot = Live.Count;
            int rc = SgLoaded(k, OnLot == stored.Count ? 0 : -21, false);
            if (rc == 0 || rc == -21) Rows.Remove(10);
            SgPageInEnd(k, rc);
            if (rc != 0 && rc != -21) { sCbBackoff[10] = CbNowUs() + 60000000; SgBackoff(10); }
            return rc;
        }
        static int Lines(string part) { return Log.FindAll(l => l.Contains(part)).Count; }

        static void ShortPageIn()
        {
            const int S = CloudedSaveGuardCore.kRcShort;
            List<string> page = new List<string>(); int[] all = new int[22];
            for (int i = 0; i < 22; i++) { page.Add(L((ulong)(100 + i), "C" + i)); all[i] = i; }
            Action open = delegate { Reset(); sSaveBarrier = false; CloudedIc.Skip = true; sCbBackoff.Clear(); sRcDropEnd.Clear(); Rows.Add(10); Paged.Add(10); sRcLots[10] = new RcLot { Census = page }; };
            // 1 of 22: not in, retried after the wait, complete, nothing twice
            open(); sRcDropEnd[10] = "re-cloud drop end"; int c6 = sC[9336], c7 = sC[9337], c8 = sC[9338];
            Ok(PageIn(page, 0) == S && Rows.Contains(10) && sSgPartial.ContainsKey(10) && SgOut().Count == 1, "short: the row and its page stay");
            Ok(Lines("recloud: FAIL page-in short lot=0x000000000000000A found=1 stored=22 lost=21 source=22 first ") == 1 && Logged(" rc=-21 after=re-cloud drop end 7 ms before why=must-load path=one-call load=1") && sC[9336] == c6 + 1, "short: the line");
            Ok(PageIn(page, all) == 1 && Live.Count == 1, "short: no second load before the wait is over");
            sCbBackoff.Clear(); Ok(PageIn(page, all) == 0 && Live.Count == 22 && Rows.Count == 0 && sSgPartial.Count == 0 && sSgShort.Count == 0, "short: the retry brings the rest, nothing twice");
            Ok(Lines("recloud: short page-in repaired lot=0x000000000000000A found=22 stored=22 load=2") == 1 && Lines("FAIL page-in short") == 1 && sC[9337] == c7 + 1, "short: the repair has its own line");
            sSaveBarrier = true; SgBegin(); Ok(!SgRefuse(false, "save"), "short: repaired, the save is written");
            // the harness op: one load of the named lot loses every third object, the retry brings them back
            open(); Ok(SgOp("saveguard-half:0x000000000000000B") == "save-guard: half load armed lot=0x000000000000000B" && PageIn(page, all) == 0 && Live.Count == 22, "half: another lot loads whole");
            open(); SgOp("saveguard-half:0x000000000000000A"); Ok(PageIn(page, all) == S && Live.Count == 14 && Rows.Contains(10) && Logged("half load lot=0x000000000000000A destroyed=8 of 22"), "half: a third is gone, the row stays");
            sCbBackoff.Clear(); Ok(PageIn(page, all) == 0 && Live.Count == 22 && Rows.Count == 0, "half: the retry is whole");
            open(); SgOp("saveguard-half:0x000000000000000A"); SgOp("saveguard-on"); Ok(PageIn(page, all) == 0 && Live.Count == 22, "half: disarmed");
            Ok(SgOp("saveguard-half:x").Contains("unknown") && SgOp("saveguard-half:0x0").Contains("unknown"), "half: a bad lot id is refused"); sC[9336] = c6 + 1; sC[9337] = c7 + 1;
            // never complete: bounded loads, one last line, the save tries again and is refused
            open(); for (int i = 0; i < 8; i++) { if (i < 6 && sSgPartial.ContainsKey(10) && sCbBackoff[10] != long.MaxValue) sCbBackoff.Clear(); PageIn(page, 0); }
            Ok(sC[9336] == c6 + 1 + CloudedSaveGuardCore.kShortLoads && Lines("FAIL page-in short") == CloudedSaveGuardCore.kShortLoads && Lines("ERROR short page-in not repaired lot=0x000000000000000A found=1 stored=22 loads=4") == 1 && sC[9338] == c8 + 1, "short for good: " + (sC[9336] - c6 - 1) + " loads, one last line");
            sCbBackoff[11] = long.MaxValue; Ok(SgWait(10) && !SgWait(11) && Rows.Contains(10) && Live.Count == 1, "short for good: still marked, still out");
            sSgPartial[12] = 1; sCbBackoff.Clear(); foreach (ulong id in sSgPartial.Keys) SgBackoff(id);   // CbWorldLoaded, after load-now gave up on 10
            Ok(SgWait(10) && sCbBackoff[10] == long.MaxValue && !sCbBackoff.ContainsKey(12) && !sCbBackoff.ContainsKey(11), "short for good: the world load does not start it again, a lot with tries left is tried"); sSgPartial.Remove(12);
            sSaveBarrier = true; SgBegin(); Ok(!SgWait(10) && PageIn(page, 0) == S && SgRefuse(false, "save") && SgOut().Contains(10) && Lines("FAIL page-in short") == CloudedSaveGuardCore.kShortLoads, "short for good: the save loads again, is refused, no more lines");
            Ok(PageIn(page, all) == 0 && SgOut().Count == 0 && !SgRefuse(false, "save"), "short for good: the save's load heals it");
            // whole lots native answers -21 for: effects, an object kept elsewhere, a replaced one
            open(); Alive[121] = true; page = new List<string>(page); page.Add(RecloudCore.EffectLine(100, 7)); sRcLots[10].Census = page; Live.Add(L(900, "C20"));
            int[] most = new int[20]; for (int i = 0; i < 20; i++) most[i] = i;
            Ok(PageIn(page, most) == -21 && Rows.Count == 0 && sSgPartial.Count == 0 && !Logged("FAIL page-in short"), "a whole -21 lot is not retried");
            // the count is equal, an object beside the page hides the lost one
            open(); page = page.GetRange(0, 22); sRcLots[10].Census = page; Alive.Clear(); Live.Add(L(900, "Z"));
            int[] but = new int[21]; for (int i = 0; i < 21; i++) but[i] = i;
            Ok(PageIn(page, but) == S && Logged("lost=1 ") && Logged(" rc=0 after=nothing known"), "an equal count with a lost object is short");
            // native without the skip (EA 1.69): no second load, also not by a save
            open(); CloudedIc.Skip = false; PageIn(page, 0); sCbBackoff.Clear(); Ok(PageIn(page, all) == 1 && Live.Count == 1, "no skip: never loaded twice");
            sSaveBarrier = true; SgBegin(); Ok(PageIn(page, all) == 1 && Live.Count == 1 && SgRefuse(false, "save"), "no skip: the save is refused");
            // other rows and results pass
            open(); Ok(SgLoaded(K(11, 3), -21, false) == -21 && SgLoaded(K(10, 22), -7, false) == -7, "a born row and a refused load are not judged here");
            Throws = true; Ok(SgLoaded(K(10, 22), -21, false) == S && Logged("page-in check threw") && Logged("unreadable"), "unreadable with lost ids: short");
            foreach (string s in page) { ulong o; if (CloudedSaveGuardCore.Id(s, out o)) Alive[o] = true; }
            Ok(SgLoaded(K(10, 22), -21, false) == -21, "unreadable with every id alive: RcFinish judges it"); Alive.Clear(); Throws = false;
            Throws = true; IdsThrow = true; Ok(SgLoaded(K(10, 22), 0, false) == S && Logged("page-in ids threw"), "not even the ids can be read: short"); Throws = IdsThrow = false;
            open(); SgFinishThrew(K(10, 22), new InvalidOperationException()); Ok(sSgShort.Count == 1 && Logged("check threw"), "a check that threw: the short lot has its entry"); Ok(Back.Count == 1 && Back[0] == 10, "a check that threw: the dead Sims of its graves go back"); sSgShort.Clear();
            open(); LineThrows = true; Ok(SgLoaded(K(10, 22), 0, false) == S && Logged("short page-in line threw"), "a throw in the short line keeps the verdict"); LineThrows = false;
            open(); sSgPartial[10] = 1; LineThrows = true; SgPageInEnd(K(10, 22), 0); LineThrows = false; Ok(!sSgPartial.ContainsKey(10) && Logged("repaired line threw"), "a throw in the repaired line: the mark still goes"); open();
            Ok(CloudedSaveGuardCore.Thrown(0, false) == -99 && CloudedSaveGuardCore.Thrown(-21, false) == -99 && CloudedSaveGuardCore.Partial(-99, 5), "a throw between load and verdict: partial, out");
            Ok(CloudedSaveGuardCore.Thrown(0, true) == 0 && CloudedSaveGuardCore.Thrown(-7, false) == -7 && CloudedSaveGuardCore.Thrown(S, true) == S, "a throw after the verdict or before the load keeps the result");
            sSgOff = true; Ok(SgLoaded(K(10, 22), -21, true) == -21 && Logged("path=sliced"), "guard off: the line only"); sSgOff = false;
            Ok(SgOnPage(10, 100) && !SgOnPage(10, 900) && !SgOnPage(11, 100), "on the page");
            Reset(); CloudedIc.Skip = false; sCbBackoff.Clear(); sRcDropEnd.Clear();
        }

        static string Did() { string r = string.Join(",", Order.ToArray()); Order.Clear(); return r; }
        static uint W0() { Order.Add("write"); return 0; }

        // review F1 (Rodney: warn, make a full copy of the save, then save): a lot written as it is over the save file, with the release default
        static void KeepCases()
        {
            List<string> src = Ls(L(1, "A"), L(2, "B"), L(3, "C"));
            SgWriteFn ea = W0;
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0);
            CloudedIc.Armed = CloudedIc.KeepRes = 1; Notices.Clear(); Order.Clear();
            Ok(SgRefuse(false, "save"), "copy: the first save is refused");
            SgBegin(); Notices.Clear(); Order.Clear();
            Ok(!SgRefuse(false, "save") && Notices.Count == 0 && Order.Count == 0, "copy: the next save is let through");
            Ok(SgKeepWrite(false, "save", ea) == 0 && Did() == "carry12,notice,write,carry13" && Notices[0].Contains("A full copy of your save is made first")
                && Logged("full copy before the write kind=save short=1 no-scripts=0: copied write=0"), "copy: told, armed, then written");
            Notices.Clear(); Ok(SgKeepWrite(false, "save", ea) == 0 && Did() == "write", "copy: one write uses the lots once");
            SgBegin(); Ok(!SgRefuse(false, "save") && SgKeepWrite(false, "save", ea) == 0 && Did() == "write" && Notices.Count == 0, "copy: once per loss, its save file holds it now");
            SgJudge(K(10, 3), src, null, 0); SgBegin(); SgRefuse(false, "save"); Ok(SgKeepWrite(false, "save", ea) == 0 && Did() == "carry12,notice,write,carry13", "copy: a new loss of the lot gets its own copy");
            // the copy failed: native refuses the write, the old save stays, the player is told, and the next save copies that old save
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save");
            SgWriteFn no = delegate { Order.Add("refused"); return 11; };
            CloudedIc.KeepRes = -1; Notices.Clear(); Order.Clear(); int rf0 = sC[9581], w0 = sC[9582];
            CloudedSaveGuardCore.Separate = true; Ok(KeptOld(SgKeepWrite(false, "save", no)) && CloudedIc.Strict == 1 && sC[9581] == rf0 + 1 && sC[9582] == w0 && Notices.Count == 1 && Logged(": copy failed write=11"), "copy failed: the old save is kept for a new name, counted, no refusal notice");
            Order.Clear(); SgBegin(); SgRefuse(false, "save"); Ok(KeptOld(SgKeepWrite(false, "save", no)) && sC[9581] == rf0 + 2 && Did() == "carry12,notice,refused,carry13", "copy failed again: kept again");
            CloudedSaveGuardCore.Separate = true; CloudedIc.KeepRes = 1; Order.Clear(); Notices.Clear(); SgBegin(); SgRefuse(false, "save"); Ok(SgKeepWrite(false, "save", ea) == 0 && Did() == "carry12,notice,write,carry13" && Notices[0].Contains("A full copy of your save is made first"), "copy refused before: the old save is whole, the next save copies it");
            // written although the copy failed (an older native ignores strict; result 0: our hook is displaced): the old save is gone, never announced as a full copy again
            foreach (int bad in new int[] { -1, 0 })
            {
                Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save");
                CloudedIc.KeepRes = bad; Notices.Clear(); Order.Clear(); rf0 = sC[9581]; w0 = sC[9582];
                Ok(SgKeepWrite(false, "save", ea) == 0 && sC[9581] == rf0 && sC[9582] == w0 + 1 && Notices.Count == 2 && Notices[1] == CloudedSaveGuardCore.kKeepFailed && Logged("written without its full copy"), "written without its copy (" + bad + "): told, counted, not called refused");
                CloudedSaveGuardCore.Separate = true; CloudedIc.KeepRes = 1; Order.Clear(); Notices.Clear(); SgBegin(); SgRefuse(false, "save"); uint next = SgKeepWrite(false, "save", ea);
                if (bad == -1) Ok(next == 0 && Did() == "carry12,notice,write,carry13", "written without its copy (-1): no copy mark, the next save of the name copies");
                else Ok(KeptOld(next) && Did() == "carry12,carry13", "written past a displaced hook (0): the next save keeps the file"); CloudedSaveGuardCore.Separate = false;
            }
            // EA's own failure before the copy: nothing written, nothing said about a copy, the copy still to be made
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save");
            CloudedIc.KeepRes = 0; Notices.Clear(); rf0 = sC[9581]; w0 = sC[9582];
            Ok(SgKeepWrite(false, "save", no) == 11 && Notices.Count == 1 && sC[9581] == rf0 && sC[9582] == w0, "EA failed before the copy: not our refusal");
            CloudedIc.KeepRes = 1; Order.Clear(); SgBegin(); SgRefuse(false, "save"); Ok(SgKeepWrite(false, "save", ea) == 0 && Did() == "carry12,notice,write,carry13", "EA failed before the copy: copied at the next save");
            Ok(CloudedSaveGuardCore.KeepRefused(true, 1, -1, 11) && !CloudedSaveGuardCore.KeepRefused(true, 1, -1, 0) && !CloudedSaveGuardCore.KeepRefused(false, 1, -1, 11) && !CloudedSaveGuardCore.KeepRefused(true, 1, 1, 11) && !CloudedSaveGuardCore.KeepRefused(true, -1, -1, 11)
                && CloudedSaveGuardCore.KeepWarned(-1, 0, 0) && CloudedSaveGuardCore.KeepWarned(1, -1, 0) && CloudedSaveGuardCore.KeepWarned(1, 0, 0) && !CloudedSaveGuardCore.KeepWarned(1, -1, 11) && !CloudedSaveGuardCore.KeepWarned(1, 1, 0) && !CloudedSaveGuardCore.KeepWarned(1, 2, 0), "copy: the refusal rules");
            // Save As: no old save of that name, the file loaded stays as it was
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save");
            CloudedIc.KeepRes = 2; Order.Clear(); SgKeepWrite(false, "save", ea); Order.Clear(); SgBegin(); SgRefuse(false, "save");
            Ok(Logged("no old save of that name") && SgKeepWrite(false, "save", ea) == 0 && Did() == "carry12,notice,write,carry13", "Save As: nothing to copy is no mark, the next save over that name copies, not refused"); CloudedIc.KeepRes = 1;
            // rule 12-27: no SaveHook retry (direct SaveGame, world change): a game save is written and warned, never refused unseen
            foreach (bool direct in new[] { true, false })
            {
                string how = direct ? "direct SaveGame" : "world change";
                Action no2 = delegate { if (direct) SaveRun.MoveReset(); else { Sims3.Gameplay.GameStates.MovingWorldName = "x"; Sims3.Gameplay.GameStates.WorldMoveRequested = true; } SaveRun.Cur = new SaveRun(); Notices.Clear(); Order.Clear(); };
                Reset(); SgShortReset(); sSgKeepUrn.Clear(); Instantiator.kCloudedSaveRefuseShort = false; CloudedSaveGuardCore.Separate = true; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save");
                CloudedIc.Armed = 1; CloudedIc.KeepRes = -1; no2(); uint got = SgKeepWrite(false, "save", ea); Ok(got == 0 && CloudedIc.Strict == 0 && Told(CloudedSaveGuardCore.kKeepFailed) && !SaveRun.Cur.sSgKeepOld, how + ", short lot, copy fails: written and warned");
                // native's answers with strict off and no copy: set aside then written (3); nor that, nothing written (-2)
                Reset(); SgShortReset(); CloudedSaveGuardCore.Separate = true; sSgKeepUrn.Clear(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save"); CloudedIc.Armed = 1; CloudedIc.KeepRes = 3; no2();
                Ok(SgKeepWrite(false, "save", ea) == 0 && Told("renamed instead") && !Told(CloudedSaveGuardCore.kKeepFailed) && SaveRun.Cur.sSgCopied, how + ", copy fails, native set it aside: told");
                Reset(); SgShortReset(); CloudedSaveGuardCore.Separate = true; sSgKeepUrn.Clear(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save"); CloudedIc.KeepRes = -2; no2();
                Ok(SgKeepWrite(false, "save", delegate { return 11u; }) == 11 && Told("was not changed") && !SaveRun.Cur.sSgKeepOld, how + ", nor set aside: not written, told");
                Reset(); SgShortReset(); CloudedSaveGuardCore.Separate = true; SgBegin(); sSgKeepUrn.Clear(); sSgKeepUrn.Add(77); CloudedIc.Armed = -1; no2();
                Ok(SgKeepWrite(false, "save", ea) == 0 && Order.Contains("write") && Notices.Count > 0 && !SaveRun.Cur.sSgKeepOld, how + ", urn, no copy to arm: written and warned");
            }
            SgShortReset(); sSgKeepUrn.Clear(); CloudedIc.Armed = CloudedIc.KeepRes = 1; Sims3.Gameplay.GameStates.MovingWorldName = null; Sims3.Gameplay.GameStates.WorldMoveRequested = false; CloudedSaveGuardCore.Separate = false;
            // no copy can be made (save hooks off, older native): refused once and told, then written with a warning
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save");
            CloudedIc.Armed = -1; Notices.Clear(); Order.Clear();
            int u0 = sC[9581];
            CloudedSaveGuardCore.Separate = true; Ok(KeptOld(SgKeepWrite(false, "save", ea)) && Did() == "carry12,carry13" && Notices.Count == 0 && sC[9581] == u0 + 1, "no copy possible: the damaged save is kept, no refusal notice"); CloudedSaveGuardCore.Separate = false;
            Notices.Clear(); SgBegin(); SgRefuse(false, "save"); Order.Clear(); Notices.Clear(); Ok(Went(NoName("save", ea)) && Warned(), "no copy possible: the next save goes too, warned");
            SgTarget("new", false); Order.Clear(); SgBegin(); SgRefuse(false, "save"); Ok(SgKeepWrite(false, "save", ea) == 0 && Did() == "carry12,notice,write" && Notices[Notices.Count - 1].Contains("No copy of your save could be made"), "no copy possible: a new name is written, warned"); CloudedSaveGuardCore.TargetGone = false;
            // nothing damaged: never refused. A trip and a town move: never refused
            Reset(); SgShortReset(); SgBegin(); Order.Clear(); Ok(SgKeepWrite(false, "save", ea) == 0 && Did() == "write", "cannot arm, nothing damaged: written");
            Reset(); SgShortReset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgBegin(); SgRefuse(true, "travel save"); Order.Clear();
            Ok(SgKeepWrite(true, "travel save", ea) == 0 && Did() == "carry12,notice,write", "cannot arm, trip: written");
            SgShortReset(); SgJudge(K(10, 3), src, null, 0); SgBegin(); SgRefuse(false, CloudedSaveGuardCore.kMove); Order.Clear();
            Ok(SgKeepWrite(false, CloudedSaveGuardCore.kMove, ea) == 0 && Did() == "carry12,notice,write", "cannot arm, town move: written");
            CloudedIc.Armed = 1;
            // town move: EA ignores the result, so strict off and native answers at the write: set aside (3), or not written (-2)
            Reset(); SgShortReset(); SgJudge(K(10, 3), src, null, 0); SgBegin(); SgRefuse(false, CloudedSaveGuardCore.kMove); CloudedIc.KeepRes = 3; Notices.Clear();
            Ok(SgKeepWrite(false, CloudedSaveGuardCore.kMove, ea) == 0 && CloudedIc.Strict == 0 && Told("renamed instead") && SaveRun.Cur.sSgCopied, "town move, copy fails, native set it aside: told");
            Reset(); SgShortReset(); SgJudge(K(10, 3), src, null, 0); SgBegin(); SgRefuse(false, CloudedSaveGuardCore.kMove); CloudedIc.KeepRes = -2; Notices.Clear();
            Ok(SgKeepWrite(false, CloudedSaveGuardCore.kMove, delegate { return 11u; }) == 11 && CloudedIc.Strict == 0 && NewNameOrTold(), "town move, nor set aside: not written, new name else told");
            CloudedIc.KeepRes = 1;
            // the backstop's own arm (nothing managed to warn of): its answer is read and told, on both write paths
            Reset(); SgShortReset(); SgBegin(); Notices.Clear(); CloudedIc.Backstop = -2; int b0 = sC[9581];
            Ok(SgKeepWrite(false, "save", delegate { return 11u; }) == 11 && Told("was not changed") && sC[9581] == b0 + 1 && CloudedIc.Backstop == 0, "backstop, not written: told and counted");
            Reset(); SgShortReset(); SgBegin(); Notices.Clear(); CloudedIc.Backstop = 3; Ok(SgKeepWrite(false, "save", ea) == 0 && Told("renamed instead") && SaveRun.Cur.sSgCopied, "backstop, set aside: told");
            Reset(); SgShortReset(); SgJudge(K(10, 3), src, null, 0); SgBegin(); SgRefuse(false, CloudedSaveGuardCore.kMove); Notices.Clear(); CloudedIc.Backstop = -2; b0 = sC[9581]; SgKeepWrite(false, CloudedSaveGuardCore.kMove, delegate { return 11u; });
            Ok(sC[9581] == b0 + 1 && Told("was not changed"), "backstop after a listed write: told");
            // a throw between the arm and EA's save: the next run disarms
            Reset(); SgShortReset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save"); Order.Clear();
            bool threw = false; try { SgKeepWrite(false, "save", delegate { throw new InvalidOperationException(); }); } catch (InvalidOperationException) { threw = true; }
            int d0 = CloudedIc.Disarmed; SgDisarm(); Ok(threw && CloudedIc.Disarmed == d0 + 1, "threw after the arm: the next run disarms");
            // a travel save leaves the save file; the travel hold writes nothing; a town move writes the save file
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); Notices.Clear(); Order.Clear();
            Ok(!SgRefuse(true, "travel save") && SgKeepWrite(true, "travel save", ea) == 0 && Did() == "carry12,notice,write,carry13" && Notices.Count == 1, "travel save: told, copied (the save after the trip writes it)");
            // a travel save and a town move that EA cannot stop are never refused: written, warned, counted
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(true, "travel save");
            // the travel copy is of the save by name: LoadFileName, or EA's travel data in a vacation world; an older native is not armed
            Ok(CloudedIc.From == "Town.sims3" && CloudedSaveGuardCore.TripSave("A.sims3:China_0x1", "B.sims3") == "A.sims3" && CloudedSaveGuardCore.TripSave("China.world", "B.sims3") == "B.sims3" && CloudedSaveGuardCore.TripSave(null, "China.world") == "", "travel copy: the save's name");
            Sims3.Gameplay.GameStates.LoadFileName = "China.world"; Sims3.Gameplay.GameStates.sTravelDataSet = new Sims3.Gameplay.TripData { mSaveName = "Home.sims3" };
            Ok(SgTripSave() == "Home.sims3", "travel copy: the home save's name from the travel data"); Sims3.Gameplay.GameStates.LoadFileName = "Town.sims3"; Sims3.Gameplay.GameStates.sTravelDataSet = null;
            CloudedIc.FromOk = -1; SgJudge(K(10, 3), src, null, 0); SgBegin(); SgRefuse(false, "save"); Order.Clear(); Ok(!SgRefuse(true, "travel save") && SgKeepWrite(true, "travel save", ea) == 0 && !Did().Contains("carry12"), "travel copy: a native without the call is not armed"); CloudedIc.FromOk = 1; SgJudge(K(10, 3), src, null, 0); SgBegin(); SgRefuse(false, "save"); Order.Clear();
            CloudedIc.KeepRes = -1; Notices.Clear(); Order.Clear(); rf0 = sC[9581]; w0 = sC[9582];
            Ok(SgKeepWrite(true, "travel save", ea) == 0 && CloudedIc.Strict == 0 && sC[9581] == rf0 && sC[9582] == w0 + 1 && Notices[1] == CloudedSaveGuardCore.kKeepFailedTrip, "travel save, copy failed: written, warned, counted");
            CloudedIc.KeepRes = 1; SgBegin(); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save"); Order.Clear(); Ok(SgKeepWrite(false, "save", ea) == 0 && Did() == "carry12,notice,write,carry13", "travel save, copy failed: the save file was not touched, the next save copies it");
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, CloudedSaveGuardCore.kMove);
            CloudedIc.KeepRes = -1; Ok(SgKeepWrite(false, CloudedSaveGuardCore.kMove, ea) == 0 && CloudedIc.Strict == 0, "town move, copy failed: not strict, written");
            CloudedSaveGuardCore.MoveCancels = true; SgJudge(K(10, 3), src, null, 0); SgRefuse(false, CloudedSaveGuardCore.kMove); SgBegin(); SgRefuse(false, CloudedSaveGuardCore.kMove);
            Notices.Clear(); Ok(Went(SgKeepWrite(false, CloudedSaveGuardCore.kMove, ea)) && CloudedIc.Strict == 0 && Told(CloudedSaveGuardCore.kKeepFailed), "town move that can be stopped, copy failed: written, warned"); CloudedSaveGuardCore.MoveCancels = false;
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); CloudedIc.KeepRes = 1;
            SgJudge(K(10, 3), src, null, 0); Order.Clear();
            Ok(!SgRefuse(false, CloudedSaveGuardCore.kMove) && SgKeepWrite(false, CloudedSaveGuardCore.kMove, ea) == 0 && Did() == "carry12,notice,write,carry13", "town move: told, copied, written");
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); Notices.Clear(); Order.Clear();
            Ok(SgRefuse(false, CloudedSaveGuardCore.kHold) && Notices.Count == 0, "travel hold: refused once, no save notice");
            SgBegin(); Ok(!SgRefuse(false, CloudedSaveGuardCore.kHold) && SgKeepWrite(false, CloudedSaveGuardCore.kHold, ea) == 0 && Did() == "write", "travel hold: nothing written, no copy");
            Ok(SgRefuse(false, CloudedSaveGuardCore.kBackground) == false && Notices.Count == 0, "background save after the question: written");
            Reset(); Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); Notices.Clear();
            Ok(SgRefuse(false, CloudedSaveGuardCore.kBackground) && Notices.Count == 0, "background save: refused, nobody told");
            // a write without the guard (harness guard off) never uses an earlier write's lots
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save");
            sSgOff = true; Order.Clear(); Ok(!SgRefuse(false, "save") && SgKeepWrite(false, "save", ea) == 0 && Did() == "write", "guard off: no copy of an earlier write's lots"); sSgOff = false;
            // a refused write leaves its lists; a write that is not live (no SgRefuse) never copies for them
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), src, null, 0); SgJudge(K(11, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); SgJudge(K(12, 3), src, null, 0);
            Ok(SgRefuse(false, "save") && sSgKeepShort.Count == 2, "a refused write: its lists stay");
            LiveCb = false; Order.Clear(); Ok(SgKeepWrite(false, "save", ea) == 0 && Did() == "write", "not live: no copy for a refused write's lots"); LiveCb = true;
            Reset(); Notices.Clear(); Order.Clear();
        }

        // CloudedSaveManifest.cs: the list of clouded lots written with every save
        // EA deleted the target before save: warn and write; one refusal and one message when no copy can be made, per save name
        static void GoneCases()
        {
            Notices.Clear();
            Sims3.Gameplay.Core.LotManager.AllLots.Add(new Sims3.Gameplay.Core.Lot { LotId = 1 });
            Sims3.Gameplay.Core.LotManager.AllLots.Add(new Sims3.Gameplay.Core.Lot { LotId = 2 });
            SgStaleTell(); Ok(Notices.Count == 0, "a load whose list named every page says nothing");
            Sims3.Gameplay.Core.LotManager.Restored = 1; Sims3.Gameplay.Core.LotManager.Kept = 2;
            SgStaleTell(); Ok(Notices.Count == 2 && Notices[0].Contains("restored") && Notices[1].Contains("kept"), "a stale load names the restored and the kept lots");
            Notices.Clear(); CloudedIc.NoFilter = 1; SgStaleTell(); Ok(Told("appear twice"), "an older page with no duplicate filter says objects may appear twice"); CloudedIc.NoFilter = 0;
            { CbCheck bh = K(10, 3); CloudedIc.Behind = 1; SgPageInEnd(bh, 0); Ok(bh.Older && sSgShort.Exists(o => o.Id == 10 && o.Older && o.Whole), "a whole behind load: not judged by the newest census, and its save makes the full copy"); CbCheck sh = K(10, 3); SgPageInEnd(sh, -21); Ok(sh.Older, "a short behind load warns like an older page, it is not held against the newest census"); CloudedIc.Behind = 0; }
            Sims3.Gameplay.Core.LotManager.AllLots.Clear(); Notices.Clear();
            List<string> src = Ls(L(1, "A"), L(2, "A"), L(3, "B"));
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; CloudedIc.CopyNow = 2; Live = new List<string>(); CloudedIc.Armed = -1; SgTarget("Town.sims3", false); SgJudge(K(10, 3), src, null, 0); Notices.Clear();
            Ok(!SgRefuse(false, "save") && SgKeepWrite(false, "save", W0) == 0, "gone target: written, not refused");
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; CloudedIc.CopyNow = 2; CloudedIc.Armed = -1; SgTarget("Town.sims3", true); SgJudge(K(10, 3), src, null, 0); Notices.Clear();
            Ok(SgRefuse(false, "save") && !Told("without a copy"), "no copy: one refusal, one message");
            SgBegin(); Ok(!SgRefuse(false, "save") && Went(SgKeepWrite(false, "save", W0)) && Told("has nothing to copy"), "next try written too, no old file");
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; CloudedIc.CopyNow = 2; CloudedIc.Armed = -1; SgTarget("Other", true); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save");
            SgTarget("Third", true); SgBegin(); SgRefuse(false, "save"); Ok(Went(SgKeepWrite(false, "save", W0)) && Told("has nothing to copy"), "another name is written too, no old file");
            CloudedSaveGuardCore.TargetGone = false; CloudedIc.Armed = 1;
        }

        // a write with no name: nothing to copy or set aside, so written as before. AsideCases has the named ones
        static bool NotOver(string kind) { Order.Clear(); SaveRun.Cur.sSgKeepOld = false; uint r = SgKeepWrite(false, kind, W0); return r == 11 && !Order.Contains("write") && NewNameOrTold(); }
        // with SaveHook over this save it writes a new name and nothing is said here; without, the player is told (docs/12393)
        static bool NewNameOrTold() { bool hook = CloudedSaveGuardCore.Separate && SaveRun.SepHas(5); return hook ? SaveRun.Cur.sSgKeepOld && !Told("Not saved under this name") : Told("Not saved under this name"); }
        static uint NoName(string kind, SgWriteFn w) { string was = sSgName; sSgName = ""; try { return SgKeepWrite(false, kind, w); } finally { sSgName = was; } }

        static void AsideCases()
        {
            Action set = delegate { SaveRun.MoveReset(); SaveRun.Cur = new SaveRun(); Reset(); RuleReset(); SgShortReset(); sSgName = "town"; CloudedSaveGuardCore.Separate = false; Rows.Add(10); sSgKeepOut.Add(10); CloudedIc.Armed = 0; CloudedIc.CopyNow = -1; CloudedIc.Asides = 0; Notices.Clear(); Order.Clear(); };
            set(); CloudedIc.AsideNow = 1;
            Ok(SgKeepWrite(false, "save", W0) == 0 && CloudedIc.Asides == 1 && Order.Contains("write") && Notices.Exists(n => n.Contains("town.sims3.keep-")), "keep write, copy fails: the old save set aside, then written");
            set(); CloudedIc.AsideNow = -1;
            Ok(SgKeepWrite(false, "save", W0) == 11 && CloudedIc.Asides == 1 && !Order.Contains("write") && NewNameOrTold(), "keep write, nothing keeps the old save: not written over");
            set(); SgKeepWrite(true, "travel save", W0); Ok(CloudedIc.Asides == 0 && Order.Contains("write"), "keep write, trip: never set aside");
            CloudedIc.Armed = 1;
        }

        static void ListCases()
        {
            SgWriteFn no = delegate { Order.Add("refused"); return 11; };
            Reset(); Notices.Clear(); Order.Clear(); CloudedIc.ListRes = 1;
            Ok(SgManifestWrite(false, "save", W0) == 0 && Did() == "carry15,write,carry16" && CloudedIc.ListStrict == 1, "list: a normal save is armed to be refused, before the write");
            SgManifestTell(); Ok(Notices.Count == 0, "list: written, nobody told");
            // the fake native: refuses while armed strict and the list fails; a lock that goes after `locked` tries
            int locked = 0; CloudedIc.ListRes = -2;
            SgWriteFn disk = delegate { bool bad = locked-- > 0; CloudedIc.ListRes = !bad ? 1 : CloudedIc.ListStrict == 1 ? -1 : -2; Order.Add(CloudedIc.ListRes == -1 ? "refused" : "write"); return CloudedIc.ListRes == -1 ? 11u : 0u; };
            Rows.Clear(); Rows.Add(10); Rows.Add(11); sSgName = "town"; CloudedSaveGuardCore.Separate = true;
            locked = 1; CloudedIc.Copies = 0;
            Ok(SgManifestWrite(false, "save", disk) == 0 && Did() == "carry15,refused,carry16,carry15,write,carry16" && CloudedIc.Copies == 0, "list a: tried once more, a short lock costs nothing");
            SgManifestTell(); Ok(Notices.Count == 0, "list a: nobody told");
            locked = 9; CloudedIc.CopyNow = 1; SaveRun.Cur = new SaveRun(); sSgName = "town";
            Ok(SgManifestWrite(false, "save", disk) == 0 && Did() == "carry15,refused,carry16,carry15,refused,carry16,carry15,write,carry16" && CloudedIc.Copies == 1 && CloudedIc.From == "town.sims3" && !SaveRun.Cur.sSgKeepOld, "list b: full copy, then written without the list");
            SgManifestTell(); SgManifestTell(); Ok(Notices.Count == 1 && Notices[0].Contains("Some of these lots may come up empty when this save is loaded: L2. A full copy"), "list b: told once, the lots named");
            // the barrier's head: the SaveHook's run is joined by the write's own
            Action hooked = delegate { SaveRun.MoveReset(); SaveRun.SepBegin(5); SaveRun.Cur = new SaveRun(); SaveRun.Cur.SepJoin(5); sSgName = "town"; Notices.Clear(); Order.Clear(); locked = 9; };
            hooked(); bool follows = SgNewNameFollows("save"); SaveRun.Cur.sSgNewName = true; Ok(follows && !SgNewNameFollows("save"), "the write under the new name has no further new name to come");
            hooked(); CloudedIc.CopyNow = -1;
            Ok(SgManifestWrite(false, "save", disk) == 11 && !Order.Contains("write") && SaveRun.Cur.sSgKeepOld, "list c: no copy, the old save is not written over; SaveHook takes a new name");
            SgManifestTell(); Ok(Notices.Count == 0, "list c: the new-name path speaks, not a list notice");
            SaveRun.Cur.sSgKeepOld = false; SaveRun.Cur.sSgNewName = true; Order.Clear();
            Ok(SgManifestWrite(false, "save", disk) == 0 && Did() == "carry15,write,carry16", "list c: under the new name it is written");
            SgManifestTell(); Ok(Notices.Count == 1 && Notices[0].Contains("loaded: L2. Free some"), "list c: warned, lots named");
            SaveRun.Cur.sSgNewName = true; Notices.Clear(); SgManifestWrite(false, "save", delegate { CloudedIc.ListRes = -2; return 13u; }); SgManifestTell();
            Ok(Notices.Count == 0, "list: a failed write is not told as saved");
            // no retry to come: written without the list, never refused (rule 12-27)
            Action<string> written = delegate(string what)
            {
                Ok(SgManifestWrite(false, "save", disk) == 11 && !Order.Contains("write"), what + ": not written over"); SgManifestTell();
                Ok(Notices.Exists(n => n.StartsWith("Not saved under this name")), what + ": told");
            };
            hooked(); CloudedSaveGuardCore.Separate = false; written("list d: no SaveHook and no copy"); CloudedSaveGuardCore.Separate = true;
            hooked(); SaveRun.MoveReset(); SaveRun.Cur = new SaveRun(); Ok(SgManifestWrite(false, "save", disk) == 0 && Order.Contains("write"), "list e: direct SaveGame, no name: written"); SgManifestTell(); Ok(Told("No full copy of your earlier save could be made"), "list e: warned");
            hooked(); Late = true; written("list f: late owner"); Late = false;
            // a late owner has no SaveHook retry to come: the old save may be set aside, then it is written
            hooked(); Late = true; CloudedIc.CopyNow = -1; CloudedIc.AsideNow = 1; CloudedIc.Asides = 0;
            Ok(SgManifestWrite(false, "save", disk) == 0 && Order.Contains("write") && CloudedIc.Asides == 1, "list f2: late owner, no copy: the old save is set aside, then written");
            Late = false; CloudedIc.AsideNow = -1; SgManifestTell();
            hooked(); Sims3.Gameplay.GameStates.MovingWorldName = "x"; Ok(SgNewNameFollows("save"), "list g0: a new town in Edit Town (name set, no move asked) is not a move"); Sims3.Gameplay.GameStates.MovingWorldName = null;
            hooked(); Sims3.Gameplay.GameStates.MovingWorldName = "x"; Sims3.Gameplay.GameStates.WorldMoveRequested = true; written("list g: world change"); Sims3.Gameplay.GameStates.MovingWorldName = null; Sims3.Gameplay.GameStates.WorldMoveRequested = false;
            // one full copy per save: a later try reuses it, a later failed copy changes nothing
            hooked(); CloudedIc.Copies = 0; CloudedIc.CopyNow = 1;
            Ok(SgManifestWrite(false, "save", disk) == 0, "list h: first try copied and written");
            CloudedIc.CopyNow = -1; locked = 9; Order.Clear();
            Ok(SgManifestWrite(false, "save", disk) == 0 && CloudedIc.Copies == 1 && !SaveRun.Cur.sSgKeepOld, "list h: second try reuses the copy, not refused");
            hooked(); CloudedIc.Copies = 0; SaveRun.Cur.sSgCopyHeld = true;
            Ok(SgManifestWrite(false, "save", disk) == 0 && CloudedIc.Copies == 0, "list i: the copy made before this write is reused");
            hooked(); CloudedIc.Copies = 0; CloudedIc.CopyNow = -1; CloudedIc.KeepRes = 1; SaveRun.Cur.sSgArmed = true;
            Ok(SgManifestWrite(false, "save", disk) == 0 && CloudedIc.Copies == 0 && SaveRun.Cur.sSgCopied && !SaveRun.Cur.sSgKeepOld, "list i2: the armed copy of this write is the save's one copy");
            bool armedSeen = false; ShortLot(); SaveRun.Cur = new SaveRun(); SgRefuse(false, "save"); SgBegin(); SgRefuse(false, "save"); SgKeepWrite(false, "save", delegate { armedSeen = SaveRun.Cur.sSgArmed; return 0u; });
            Ok(armedSeen && !SaveRun.Cur.sSgArmed, "list i3: the write sees the armed copy, and only the write");
            hooked(); CloudedSaveGuardCore.Separate = false; Rows.Clear(); SgManifestWrite(false, "save", disk); SgManifestTell();
            Ok(Notices.Count == 1 && !Notices[0].Contains("lots may") && !Notices[0].Contains(": ."), "list j: no clouded lot, no lot sentence");
            Rows.Add(10); Rows.Add(11); SaveRun.MoveReset(); SaveRun.Cur = new SaveRun(); CloudedIc.CopyNow = -1; locked = 99;
            SaveRun.Cur.sSgKeepOld = false; Notices.Clear(); Order.Clear();
            Ok(SgManifestWrite(true, "travel save", disk) == 0 && Did() == "carry15,write,carry16" && CloudedIc.ListStrict == 0, "list failed, travel save: never refused"); SgManifestTell();
            Ok(Notices.Count == 1 && Notices[0].StartsWith("Your game was saved, but"), "list failed, travel save: warned");
            CloudedSaveGuardCore.MoveCancels = true; Notices.Clear(); locked = 99;
            CloudedIc.Asides = 0; CloudedIc.AsideNow = 1; sSgName = "town";
            Ok(SgManifestWrite(false, CloudedSaveGuardCore.kMove, disk) == 0 && CloudedIc.Asides == 1 && !SaveRun.Cur.sSgKeepOld, "list failed, town move, no copy: the old save set aside, then written"); SgManifestTell(); Ok(Notices.Count == 2 && Notices[0].Contains("town.sims3.keep-"), "list failed, town move: told where the old save is, and warned");
            SaveRun.Cur = new SaveRun(); CloudedIc.AsideNow = -1; sSgName = "town"; Notices.Clear(); Order.Clear(); locked = 99;
            Ok(SgManifestWrite(false, CloudedSaveGuardCore.kMove, disk) == 11 && !Order.Contains("write") && Notices.Count == 1 && Notices[0].StartsWith("Not saved under this name"), "list failed, town move, no copy and no setting aside: not written over");
            CloudedSaveGuardCore.MoveCancels = false; Notices.Clear(); Order.Clear(); locked = 0; SaveRun.Cur.sSgKeepOld = false;
            Ok(SgManifestWrite(false, "save", disk) == 0 && Did() == "carry15,write,carry16" && CloudedIc.ListStrict == 1, "list: the next save writes it again"); SgManifestTell(); Ok(Notices.Count == 0, "list: nothing left to tell");
            // a redo of the same save (SbRunRedo): a write that went without the list, then one that wrote it; nothing is left to tell
            CloudedSaveGuardCore.MoveCancels = true; locked = 99; CloudedIc.AsideNow = 1; Ok(SgManifestWrite(false, CloudedSaveGuardCore.kMove, disk) == 0, "list: the first write of the redo went without the list"); CloudedSaveGuardCore.MoveCancels = false; Notices.Clear(); locked = 0; SaveRun.Cur.sSgKeepOld = false; Order.Clear();   // the set-aside notice is told at once; only the pending warning counts here
            Ok(SgManifestWrite(false, "save", disk) == 0 && Did() == "carry15,write,carry16", "list: written again in the same save"); SgManifestTell(); Ok(Notices.Count == 0, "list: a later good write of the same save clears the earlier warning");
            Rows.Clear(); sSgName = ""; CloudedIc.CopyNow = 0;
            CloudedIc.ListRes = -1; Notices.Clear(); Order.Clear();
            Ok(SgManifestWrite(false, CloudedSaveGuardCore.kHold, W0) == 0 && Did() == "write", "travel hold: writes nothing, not armed");
            LiveCb = false; Ok(SgManifestWrite(false, "save", W0) == 0 && Did() == "write", "not live: not armed"); LiveCb = true;
            CloudedIc.ListArmed = -1; Ok(SgManifestWrite(false, "save", W0) == 0 && Did() == "carry15,write", "older native: its answer is not used"); CloudedIc.ListArmed = 1;
            SgManifestTell(); Ok(Notices.Count == 0, "hold, not live, older native: nobody told");
            Reset(); Order.Clear();
        }

        // a save whose retry ran: only a lot it tried counts as asked (SgTried)
        static void BeginTry() { SgBegin(); bool h = Homes, p = SimPending; Homes = SimPending = true; sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs + 100; SgRetry(false, new List<ulong>()); Homes = h; SimPending = p; }   // every page-in waits: the lot stays out, but was tried
        static bool Write(string kind) { SgBegin(); return SgOutRefuse(SgOutChecked(), false, kind); }
        static bool WriteTried(string kind) { BeginTry(); return SgOutRefuse(SgOutChecked(), false, kind); }
        static void Throwing()
        {
            // a save check of ours that throws: refused once with a log line, then allowed
            Reset(); Rows.Add(10); Def.Add(10); CloudedIc.CountThrows = true;
            Ok(Write("save") && Logged("out list threw InvalidOperationException"), "throw: the first save is refused, logged and told");
            Ok(!Write("save") && sSgKeepNoScript.Count == 1, "throw: the next save is written, after a full copy");
            // a lot known to be out is still refused at every save once the check works, and the throw is forgotten
            CloudedIc.CountThrows = false;
            Ok(WriteTried("save") && !WriteTried("save") && !sSgNoScript.ContainsKey(kSgOutThrew), "known out: its own refusal, then allowed");
            Rows.Clear(); Def.Clear(); CloudedIc.CountThrows = true;
            Ok(Write("save") && !Write("save"), "throw again after a good check: refused once again");
            SgShortReset(); Ok(Write("save"), "throw: a world quit asks again");
            // the short check and the urn check: the same rule
            Reset(); SgCheckFn bad = delegate { throw new InvalidOperationException("x"); };
            Ok(SgChecked(kSgShortThrew, "short check", false, "save", bad) && Logged("short check threw"), "throwing check: refused once");
            SgBegin(); Ok(!SgOutRefuse(new List<ulong>(), false, "save") && !SgChecked(kSgShortThrew, "short check", false, "save", bad) && sSgKeepNoScript.Count == 1, "throwing check: then allowed, one copy entry");
            SgBegin(); Ok(!SgChecked(kSgShortThrew, "short check", false, "save", delegate { return false; }) && !sSgNoScript.ContainsKey(kSgShortThrew) && SgChecked(kSgShortThrew, "short check", false, "save", bad), "throwing check: reset by a good one");
            // a trip while the out list throws: held once with a warning, then allowed; the save's own refusal is not used up
            Reset(); Notices.Clear(); CloudedIc.CountThrows = true;
            bool counted = SgOutCount() == -1; SgTripCheck(); SgTripCheck();
            Ok(counted && Notices.Count == 1 && Notices[0] == CloudedSaveGuardCore.kTripCheckThrew, "trip: warned once, not held");
            Ok(Write("save"), "trip: the save still has its own refusal");
            CloudedIc.CountThrows = false; SgTripCheck(); CloudedIc.CountThrows = true; SgTripCheck(); Ok(Notices.FindAll(x => x == CloudedSaveGuardCore.kTripCheckThrew).Count == 2, "trip: a good check arms it again");
            Reset(); Notices.Clear(); sSgShort.Add(new SgEntry { Id = 1 }); sSgShort.Add(new SgEntry { Id = 2, Unproven = true }); sSgNoScript[3] = "x"; sSgNoScript[kSgShortThrew] = "x";
            SgTripLoss(); Ok(Notices.Count == 2 && Notices[0] == CloudedSaveGuardCore.LostTripNotice("L1") && Notices[1] == CloudedSaveGuardCore.NoScriptTripNotice("L1"), "trip: proven loss and no scripts are warned");
            Notices.Clear(); SgMarkCopied(1, "|a|"); SgMarkCopied(3, "|a|"); SgTripLoss(); Ok(Notices.Count == 0, "trip: copied lots are not warned again");
            // a refusal found before the throw stays, also when the thrown key was asked before
            Reset(); SgCheckFn late = delegate { sSgRefused = true; throw new InvalidOperationException("late"); };
            SgChecked(kSgShortThrew, "short check", false, "save", delegate { throw new InvalidOperationException("x"); }); SgBegin();
            Ok(SgChecked(kSgShortThrew, "short check", false, "save", late), "throw after a refusal: still refused");
            // a check that keeps throwing after its copy: written, told every time, no new copy
            Reset(); Notices.Clear(); CloudedIc.CountThrows = true; CloudedIc.Armed = CloudedIc.KeepRes = 1; sSgKeepShort.Clear();
            Write("save"); Ok(!Write("save") && SgKeepWrite(false, "save", W0) == 0, "always throws: copied once");
            for (int i = 0; i < 2; i++) { Notices.Clear(); Order.Clear(); Ok(!Write("save") && SgKeepWrite(false, "save", W0) == 0 && Did() == "notice,write" && Notices[0] == CloudedSaveGuardCore.kCheckThrewAgain, "always throws: written and told, no new copy"); }
            CloudedIc.CountThrows = false;
            // SgRefuse itself goes through the rule
            Reset(); sCbChecks.Add(null); bool refused = false;
            try { refused = SgRefuse(false, "save"); } catch (Exception) { }
            Ok(refused && Logged("short check threw"), "SgRefuse: a throw does not reach EA");
            // page in first: the retry goes on past the plain ceiling, up to the travel one
            Reset(); Rows.Add(10); PageInAfter = 1000; Instantiator.kCloudedSavePageInFirst = true;
            sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryTravelMs + 300; SgRetry(false, new List<ulong>());
            Ok(How.Count >= 1, "page in first: retries past the plain ceiling");
            Reset(); Rows.Add(10); PageInAfter = 1000;
            sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs - 300; SgRetry(false, new List<ulong>());
            Ok(How.Count == 0, "page in first off: the plain ceiling");
            Reset();
        }

        static uint W3() { Fixes.Order.Add("write"); return 3; }
        static bool Short(string kind) { SgBegin(); return SgRefuse(false, kind); }
        static uint UrnWrite(ulong urn) { sSgKeepUrn.Add(urn); Order.Clear(); CloudedIc.Urn.Clear(); return SgKeepWrite(false, "save", W0); }
        static bool Ran(string step) { return step == "carry33" ? CloudedIc.Urn.Contains(33) : step == "carry34" ? CloudedIc.Urn.Contains(34) : Order.Contains(step); }
        static string sWas, sWasName; static bool sWasSep;
        static void Grave(string name) { if (!CloudedIc.Disk.On) { sWas = Sims3.Gameplay.GameStates.LoadFileName; sWasName = sSgName; sWasSep = CloudedSaveGuardCore.Separate; } CloudedIc.Disk.New(1); Session(name); }
        static void Done() { CloudedIc.Disk.On = false; CloudedSaveGuardCore.Separate = sWasSep; Sims3.Gameplay.GameStates.LoadFileName = sWas; sSgName = sWasName; SaveRun.Cur.sSgKeepOld = false; }
        // a save without a grave urn goes through: one notice per save name, told again only when worse, the grave stays in a file
        static void UrnSaveThrough()
        {
            string was = Sims3.Gameplay.GameStates.LoadFileName; bool sep = CloudedSaveGuardCore.Separate;
            Grave("town"); DiskSave("save", 1); Ok(DiskSave("save", 1) == 0 && DiskSave("save", 1) == 0 && Notices.Count == 1, "urn: three saves, one notice");
            sSgNoCopy.Clear(); CloudedIc.Disk.NoCopy = true; sSgKeepUrn.Add(1); Ok(KeptOld(DiskSave("save", 2)) && Notices.Count == 2 && Told("new name") && CloudedIc.Disk.Kept(1), "urn: a copy and then none is told again");
            Ok(KeptOld(DiskSave("save", 2)) && Notices.Count == 2, "urn: the worse state is told once");
            SgUrnBack(2); Ok(KeptOld(DiskSave("save", 2)) && Notices.Count == 3, "urn back: missing again is told again");
            Grave("town"); CloudedSaveGuardCore.Separate = false; CloudedIc.Disk.NoCopy = true; Ok(DiskSave("save", 1) == 0 && Told("the save from before was kept") && CloudedIc.Disk.Kept(1), "urn: a failed copy keeps the old save by name");
            Ok(DiskSave("save", 1) == 0 && CloudedIc.Disk.Keeps.Count == 1 && Notices.Count == 1, "urn: it is kept once per save name");
            Grave("town"); CloudedIc.Disk.NoCopy = true; DiskSave("save", 1); CloudedIc.Disk.NoCopy = false; Ok(DiskSave("save", 1) == 0 && CloudedIc.Disk.Kept(1) && CloudedIc.Disk.Keeps.Count == 1, "urn: a held file is copied at the next save that can");
            Grave("town"); Rows.Add(10); Def.Add(10); sSgKeepOut.Add(10); CloudedIc.Disk.NoCopy = true; CloudedIc.Strict = 9; Ok(KeptOld(DiskSave("save", 1)) && CloudedIc.Disk.Files["town.sims3"].Contains(1), "urn: with a lot out and no copy the old save is not written");
            Grave("town"); Rows.Add(10); Def.Add(10); sSgKeepOut.Add(10); CloudedIc.Disk.NoCopy = true; Ok(DiskSave(CloudedSaveGuardCore.kMove, 1) == 0 && CloudedIc.Disk.Kept(1), "urn: a mixed town move without a copy keeps the grave");
            Grave("town"); Ok(DiskSave(CloudedSaveGuardCore.kMove, 1) == 0 && CloudedIc.Disk.Kept(1) && Told("A full copy"), "urn: a town move copies and says so");
            CloudedIc.Disk.On = false; CloudedSaveGuardCore.Separate = sep; RuleReset(); Sims3.Gameplay.GameStates.LoadFileName = was;
        }
        // the rule: grave 1 is in town.sims3 and no longer in the world; whatever happens, a file on disk keeps it
        static uint DiskSave(string kind, ulong missing) { if (missing != 0) sSgKeepUrn.Add(missing); return SgKeepWrite(false, kind, delegate { return CloudedIc.Disk.Write(sSgName + ".sims3", new List<ulong>(missing == 0 ? new ulong[] { 1 } : new ulong[0])); }); }
        static void Session(string name) { RuleReset(); SaveRun.Cur.sSgKeepOld = false; sSgName = name; Sims3.Gameplay.GameStates.LoadFileName = name + ".sims3"; CloudedSaveGuardCore.Separate = true; CloudedIc.Disk.Displaced = false; }
        static void UrnRule()
        {
            string was = Sims3.Gameplay.GameStates.LoadFileName; bool sep = CloudedSaveGuardCore.Separate;
            CloudedIc.Disk.New(1); Session("town"); CloudedIc.Disk.NoCopy = true; DiskSave("save", 1); SgUrnBack(1); DiskSave("save", 1);
            Ok(CloudedIc.Disk.Has(1), "urn rule (a): urn back, nothing written, missing again");
            CloudedIc.Disk.New(1); Session("town"); CloudedIc.Disk.NoCopy = true; DiskSave("save", 1); uint r = DiskSave("save", 1);
            Ok(CloudedIc.Disk.Has(1) && KeptOld(r) && Told("new name"), "urn rule (b): the copy fails twice, a new name both times");
            CloudedIc.Disk.New(1); Session("town"); CloudedIc.Disk.NoCopy = true; DiskSave("save", 1); Session("town"); DiskSave("save", 1);
            Ok(CloudedIc.Disk.Has(1), "urn rule (c): restart between two saves");
            CloudedIc.Disk.New(1); Session("town"); CloudedIc.Disk.NoCopy = true; DiskSave("save", 1);
            CloudedIc.Disk.NoCopy = false; Session("town2"); DiskSave("save", 0); CloudedIc.Disk.NoCopy = true; DiskSave("save", 1);
            Ok(CloudedIc.Disk.Files["town2.sims3"].Contains(1) && CloudedIc.Disk.Has(1), "urn rule (d): our own fallback name is protected like any other");
            CloudedIc.Disk.New(1); Session("town"); CloudedIc.Disk.NoCopy = CloudedIc.Disk.NoRename = true; Rows.Add(10); Def.Add(10); sSgKeepOut.Add(10); DiskSave(CloudedSaveGuardCore.kMove, 1);
            Ok(CloudedIc.Disk.Has(1), "urn rule (e): missing urn and damaged lot, town move, no copy and no rename");
            CloudedIc.Disk.New(1); Session("town"); CloudedIc.Disk.NoCopy = true; DiskSave(CloudedSaveGuardCore.kMove, 1);
            Ok(CloudedIc.Disk.Has(1) && CloudedIc.Disk.Keeps.Count == 1 && !SaveRun.Cur.sSgKeepOld, "urn rule: town move, no copy, the old save is renamed");
            CloudedIc.Disk.New(1); Session("town"); CloudedIc.Disk.Displaced = true; DiskSave("save", 1);
            Ok(CloudedIc.Disk.Has(1), "urn rule (f): save hook displaced");
            CloudedIc.Disk.New(1); Session("town"); DiskSave("save", 1); int n = CloudedIc.Disk.Keeps.Count; DiskSave("save", 1);
            Ok(n == 1 && CloudedIc.Disk.Keeps.Count == 1, "urn rule: the second save needs no second copy");
            CloudedIc.Disk.On = false; CloudedSaveGuardCore.Separate = sep; RuleReset(); Sims3.Gameplay.GameStates.LoadFileName = was;
        }
        static void RuleReset() { Reset(); SgShortReset(); CloudedIc.Urn.Clear(); CloudedIc.UrnKeep = 1; sSgKeepUrn.Clear(); sSgKeepShort.Clear(); Instantiator.kCloudedSaveRefuseShort = false; CloudedIc.Armed = CloudedIc.KeepRes = 1; CloudedIc.Refusals = 0; sSgNoRun = false; sSgNoCopy.Clear(); Homes = SimPending = WaitOnly = false; Notices.Clear(); Order.Clear(); PageInAfter = 1000; }
        static void ShortLot() { RuleReset(); Live = Ls(L(1, "A"), L(2, "B")); SgJudge(K(10, 3), Ls(L(1, "A"), L(2, "B"), L(3, "C")), null, 0); }
        static void OutLot() { RuleReset(); Rows.Add(10); Def.Add(10); }
        static bool KeptOld(uint r) { bool k = SaveRun.Cur.sSgKeepOld; SaveRun.Cur.sSgKeepOld = false; return r == 11 && k; }
        static bool Went(uint r) { return r == 0 && Did().Contains("write") && !SaveRun.Cur.sSgKeepOld; }
        static bool Warned() { return Told("No copy of your save could be made") || Told("No copy could be made") || Told("No safety copy could be made") || Told(CloudedSaveGuardCore.kKeepFailed); }
        static bool Told(string part) { return Notices.Exists(n => n.Contains(part)); }

        // Rodney 2026-12-24: the copy mark counts only for a real copy of that save name; no copy is never silent
        static void RuleCases()
        {
            const string move = CloudedSaveGuardCore.kMove, noCopy = "No copy of your save could be made";
            // (a) world quit drops the trip hold's question and the copy marks
            OutLot(); Ok(WriteTried(CloudedSaveGuardCore.kHold) && WriteTried("save") && !WriteTried("save") && SgKeepWrite(false, "save", W0) == 0 && sSgOutHeld.Count == 1 && sSgOutKept.Count == 1, "quit: held and copied");
            SgShortReset(); Ok(sSgOutHeld.Count == 0 && sSgOutKept.Count == 0, "quit: the hold's question and the copy marks are gone");

            // (b) Save As (no old file of that name), then the old name: a copy is made; the Save As name copies too once it has a file
            OutLot(); WriteTried("save"); SgTarget("town2", false); CloudedIc.KeepRes = 2; Ok(!WriteTried("save") && SgKeepWrite(false, "save", W0) == 0 && sSgOutKept.Count == 0, "Save As, out lot: no mark");
            foreach (string name in new string[] { "town", "town2" })
            {
                SgTarget(name, true); CloudedIc.KeepRes = 1; Order.Clear();
                Ok(!WriteTried("save") && SgKeepWrite(false, "save", W0) == 0 && Did() == "carry12,write,carry13" + (name == "town2" ? ",notice" : ""), "Save As, out lot: " + name + " copies (town2 was written without one: said so)");
            }
            ShortLot(); Short("save"); SgTarget("town2", false); CloudedIc.KeepRes = 2; Ok(!Short("save") && SgKeepWrite(false, "save", W0) == 0, "Save As, short lot: written");
            SgTarget("town", true); CloudedIc.KeepRes = 1; Order.Clear(); Ok(!Short("save") && SgKeepWrite(false, "save", W0) == 0 && Did() == "carry12,notice,write,carry13", "Save As, short lot: the old name copies");
            // a grave urn: every name that is written over gets its own copy, once
            Grave("town"); CloudedIc.Disk.Add("town2.sims3", 2); SgTarget("town2", true); Ok(DiskSave("save", 2) == 0 && CloudedIc.Disk.Kept(2) && CloudedIc.Disk.Kept(1) == false, "Save As, urn: the file written over is copied");
            sSgName = "town"; Ok(DiskSave("save", 2) == 0 && CloudedIc.Disk.Kept(1) && Told("town.sims3.keep-"), "Save As, urn: the old name copies");
            Done();

            // a copy counts for the save name it was made of, and for no name
            ShortLot(); Short("save"); Ok(!Short("save") && SgKeepWrite(false, "save", W0) == 0, "name, short lot: copied"); SgTarget("town2", true); Order.Clear(); Ok(!Short("save") && SgKeepWrite(false, "save", W0) == 0 && Did() == "carry12,notice,write,carry13", "name, short lot: another name copies");
            Grave("town"); CloudedIc.Disk.Add("town2.sims3", 2); DiskSave("save", 1); Ok(DiskSave("save", 1) == 0 && CloudedIc.Disk.Keeps.Count == 1, "name, urn: copied once"); SgTarget("town2", true); Ok(DiskSave("save", 1) == 0 && CloudedIc.Disk.Keeps.Count == 2 && CloudedIc.Disk.Kept(2), "name, urn: another name copies"); Done();
            RuleReset(); SgNoScript(12, "t"); Write("save"); Ok(!Write("save") && SgKeepWrite(false, "save", W0) == 0, "name, no scripts: copied"); SgTarget("town2", true); Order.Clear(); Ok(!Write("save") && SgKeepWrite(false, "save", W0) == 0 && Did() == "carry12,notice,write,carry13", "name, no scripts: another name copies");
            RuleReset(); SgTarget("", true); sSgKeepUrn.Add(77); Ok(SgKeepWrite(false, "save", W0) == 0, "name: no save name, no mark");

            // (c) a town move with no copy goes, warned; the next save is never written without a copy or a word
            OutLot(); CloudedIc.Armed = 0; Ok(WriteTried(move) && !WriteTried(move) && SgKeepWrite(false, move, W0) == 0 && Did() == "carry12,write,notice" && sSgOutKept.Count == 0, "no copy, out lot: the move goes, warned");
            Order.Clear(); Ok(!WriteTried(move) && SgKeepWrite(false, move, W0) == 0 && Did() == "carry12,write,notice" && Told(CloudedSaveGuardCore.kKeepFailed), "no copy, a lot already told: the failed copy is told again");
            Order.Clear(); Notices.Clear(); Ok(WriteTried("save") && !WriteTried("save") && Went(NoName("save", W0)) && Warned(), "no copy, out lot: the save after the move goes, warned");
            ShortLot(); CloudedIc.Armed = 0; Ok(!Short(move) && SgKeepWrite(false, move, W0) == 0 && Did() == "carry12,notice,write" && Told(noCopy), "no copy, short lot: the move goes, warned");
            CloudedSaveGuardCore.Separate = true; Notices.Clear(); Short("save"); Ok(!Short("save") && KeptOld(SgKeepWrite(false, "save", W0)) && !Did().Contains("write") && !Told("Not saved:"), "no copy, short lot: the save after the move keeps the file"); CloudedSaveGuardCore.Separate = false;
            Order.Clear(); Notices.Clear(); Ok(!Short("save") && Went(NoName("save", W0)) && Warned(), "no copy, short lot: written and warned at every try");
            RuleReset(); CloudedSaveGuardCore.MoveCancels = CloudedSaveGuardCore.Separate = true; ShortLot(); CloudedSaveGuardCore.MoveCancels = CloudedSaveGuardCore.Separate = true; CloudedIc.Armed = 0; Order.Clear(); Notices.Clear(); SaveRun.Cur.sSgWrite = true; bool sh = Short(move); SaveRun.Cur.sSgWrite = false; uint mr = NoName(move, W0); string md = Did(); Ok(!sh && mr == 0 && md.Contains("write") && Told(noCopy), "a town move EA can stop, hook armed, no copy: goes, warned"); CloudedSaveGuardCore.MoveCancels = CloudedSaveGuardCore.Separate = false;
            // a town move EA can stop is never armed strict (RefuseAllowed): with the hook armed, a failed copy cannot refuse it
            RuleReset(); CloudedSaveGuardCore.MoveCancels = CloudedSaveGuardCore.Separate = true; ShortLot(); CloudedSaveGuardCore.MoveCancels = CloudedSaveGuardCore.Separate = true; CloudedIc.Armed = 1; CloudedIc.Strict = 9; Order.Clear(); Notices.Clear(); SaveRun.Cur.sSgWrite = true; Short(move); SaveRun.Cur.sSgWrite = false; uint mr2 = SgKeepWrite(false, move, W0); Ok(mr2 == 0 && CloudedIc.Strict == 0 && Did().Contains("write"), "a town move EA can stop, hook armed: armed not strict, written"); CloudedSaveGuardCore.MoveCancels = CloudedSaveGuardCore.Separate = false;
            // a short lot judged in a write whose copy copy-first made: that file holds it, so the next save makes no second copy
            ShortLot(); Short("save"); Ok(!Short("save"), "held, short lot: let through"); SaveRun.Cur.sSgCopyHeld = true; Order.Clear(); Ok(SgKeepWrite(false, "save", W0) == 0 && Did() == "write", "held, short lot: copy-first made the copy, written"); SaveRun.Cur.sSgCopyHeld = false;
            Order.Clear(); Notices.Clear(); Ok(!Short("save") && SgKeepWrite(false, "save", W0) == 0 && Did() == "write", "held, short lot: the next save makes no second copy");
            // the separate-save hook and no armed copy: a lot out or without scripts in the write is refused there (the old file is kept), not written
            RuleReset(); CloudedIc.Armed = 0; CloudedSaveGuardCore.Separate = true; SgBegin(); sSgKeepOut.Add(10); Log.Clear(); Order.Clear(); Ok(KeptOld(SgKeepWrite(false, "save", W0)) && !Did().Contains("write") && Logged("no full copy could be armed kind=save arm=0 out=1"), "separate, no copy, lot out: the old file is kept");
            RuleReset(); CloudedIc.Armed = 0; SgBegin(); sSgKeepNoScript.Add(12); Log.Clear(); Order.Clear(); Ok(KeptOld(SgKeepWrite(false, "save", W0)) && !Did().Contains("write") && Logged("refused, no full copy could be armed kind=save arm=0 out=0 short=0 no-scripts=1"), "separate, no copy, no scripts: the old file is kept"); CloudedSaveGuardCore.Separate = false;
            // Written lets this save through (Save As over a name: the target is gone) although a separate save is allowed: never refused
            RuleReset(); CloudedIc.Armed = 0; CloudedSaveGuardCore.Separate = true; SgBegin(); CloudedSaveGuardCore.TargetGone = true; sSgKeepNoScript.Add(12); Order.Clear(); Ok(Went(SgKeepWrite(false, "save", W0)), "target gone, separate, no copy: written, not refused"); CloudedSaveGuardCore.TargetGone = CloudedSaveGuardCore.Separate = false;
            // armed, but the native cannot refuse (older): the out lot is not written over the save, a separate save keeps the file
            RuleReset(); CloudedIc.Refusals = -1; CloudedSaveGuardCore.Separate = true; SgBegin(); sSgKeepOut.Add(10); Order.Clear(); Ok(KeptOld(SgKeepWrite(false, "save", W0)) && !Did().Contains("write"), "older native, separate, lot out: the old file is kept"); CloudedSaveGuardCore.Separate = false; CloudedIc.Refusals = 0;
            // a full copy made for an out lot under one save name saves nothing of another name: Save As copies its own
            RuleReset(); sSgName = "town2"; sSgOutKept[10] = "|town|"; SgBegin(); sSgKeepOut.Add(10); Order.Clear(); uint orr = SgKeepWrite(false, "save", W0); string od = Did(); Ok(orr == 0 && od.StartsWith("carry12") && od.Contains("write"), "out lot copied for another name: this name gets its own copy, got " + od); sSgOutKept.Clear(); sSgName = "";
            RuleReset(); CloudedIc.Armed = 0; SgNoScript(12, "t"); Ok(Write("save") && !Told("without a copy"), "no copy, no scripts: the first refusal promises nothing");
            Order.Clear(); Notices.Clear(); Ok(!Write("save") && Went(NoName("save", W0)) && Warned(), "no copy, no scripts: written, warned"); Order.Clear(); Notices.Clear(); Ok(!Write("save") && Went(NoName("save", W0)) && Warned(), "no copy, no scripts: and at every try");
            SgTarget("new", false); Ok(!Write("save") && SgKeepWrite(false, "save", W0) == 0, "no copy, no scripts: a new name is written");
            // an older native ignores strict: short and scriptless lots are refused before the write, and not promised a copy
            ShortLot(); CloudedIc.Refusals = -1; Ok(SgRefuse(false, "save") && !Told("without a copy"), "older native, short lot: the first refusal promises nothing");
            Order.Clear(); Notices.Clear(); Ok(!Short("save") && Went(NoName("save", W0)) && Told("A full copy of your save is made first"), "older native, short lot: written, copy armed, told");
            RuleReset(); CloudedIc.Refusals = -1; CloudedIc.CopyNow = 1; SgNoScript(12, "t"); Write("save"); Order.Clear(); Notices.Clear(); Ok(!Write("save") && Went(SgKeepWrite(false, "save", W0)) && Told("A full copy of your save is made first"), "older native, no scripts: written, copy armed, told");
            // only out lots and no copy: never told that the next save goes without one
            OutLot(); CloudedIc.Armed = 0; WriteTried("save"); Order.Clear(); Notices.Clear(); Ok(!WriteTried("save") && Went(NoName("save", W0)) && Warned(), "no copy, out lot: written, warned"); Order.Clear(); Notices.Clear(); Ok(!WriteTried("save") && Went(NoName("save", W0)) && Warned(), "no copy, out lot: and at every try");
            Grave("town"); CloudedIc.Disk.NoCopy = true; Ok(DiskSave(move, 1) == 0 && CloudedIc.Disk.Kept(1) && Told("the save from before was kept"), "no copy, urn: the move goes, the old save renamed, warned"); Done();
            RuleReset(); CloudedIc.Armed = 0; sSgKeepUrn.Add(77); Ok(SgKeepWrite(false, move, W0) == 0, "no copy, urn: the move goes"); Order.Clear();
            sSgKeepUrn.Add(77); Order.Clear(); Notices.Clear(); Ok(Went(SgKeepWrite(false, "save", W0)) && Notices.Count == 0, "no copy, urn: the save after the move goes, warned");
            CloudedSaveGuardCore.Separate = true; Notices.Clear(); SgBegin(); sSgKeepUrn.Add(77); Ok(Went(SgKeepWrite(false, "save", W0)) && Notices.Count == 0, "no copy, urn, separate save on: written, warned"); CloudedSaveGuardCore.Separate = false;

            // (d) in flight at the first save, failing at the second: that one is the lot's first refusal
            OutLot(); BeginTry(); sSpiFlight = 10; Ok(SgOutRefuse(SgOut(), false, "save") && sSgOutAsked.Count == 0, "in flight: refused, not counted as asked"); sSpiFlight = 0;
            Ok(WriteTried("save") && sSgOutAsked.Count == 1, "in flight, then failing: refused, not written");
            Ok(!WriteTried("save"), "in flight, then failing: the save after that goes");

            // a failed write never says "Saved", with a new copy or an earlier one
            OutLot(); WriteTried("save"); Ok(!WriteTried("save") && SgKeepWrite(false, "save", W3) == 3 && !Told("Saved with lots"), "failed write after a copy: not called saved");
            Notices.Clear(); Ok(!WriteTried("save") && SgKeepWrite(false, "save", W3) == 3 && !Told("Saved with lots"), "failed write, earlier copy: not called saved");

            // an older native ignores strict: refused before the write
            OutLot(); WriteTried("save"); CloudedIc.Refusals = -1; CloudedIc.CopyNow = 1; Order.Clear(); Notices.Clear(); Ok(!WriteTried("save") && Went(SgKeepWrite(false, "save", W0)) && Notices.Count > 0, "older native, out lot: written, copy armed, told");
            // with the separate-save hook a lot out is refused at the write when no copy can be relied on: an older native (op 14 -1) arms the
            // copy but ignores strict, so its armed copy counts as none and the old file is kept for a new name, never written over
            RuleReset(); CloudedIc.Refusals = -1; CloudedSaveGuardCore.Separate = true; SgBegin(); sSgKeepOut.Add(10); Log.Clear(); Order.Clear(); Ok(KeptOld(SgKeepWrite(false, "save", W0)) && !Did().Contains("write") && Logged("no full copy could be armed kind=save arm=1 out=1"), "separate, older native, lot out: the old file is kept"); CloudedSaveGuardCore.Separate = false;

            // a displaced save hook is seen after one write; that one says no copy was made, the next is refused
            OutLot(); WriteTried("save"); CloudedIc.KeepRes = 0; Ok(!WriteTried("save") && SgKeepWrite(false, "save", W0) == 0 && Told("No safety copy could be made") && sSgOutKept.Count == 0, "hook displaced: written once, said so, no mark");
            Order.Clear(); Notices.Clear(); Ok(!WriteTried("save") && NotOver("save"), "hook displaced: then not written over without a copy");
            // and the copy made once the hook works again is of that file: not called the old save
            sSgNoRun = false; CloudedIc.KeepRes = 1; Notices.Clear(); Order.Clear(); Ok(!WriteTried("save") && SgKeepWrite(false, "save", W0) == 0 && Notices.Count == 1 && Told("may already miss content") && Did() == "carry12,write,carry13,notice", "after a copy-less write: a lot already reported is still told that the copy misses content");
            Notices.Clear(); Order.Clear(); Ok(!WriteTried("save") && SgKeepWrite(false, "save", W0) == 0 && Notices.Count == 0, "and only once");
            ShortLot(); Short("save"); CloudedIc.Armed = 0; Short("save"); SgKeepWrite(false, CloudedSaveGuardCore.kMove, W0); CloudedIc.Armed = 1; Notices.Clear(); Short("save"); Ok(SgKeepWrite(false, "save", W0) == 0 && Told("may already miss content"), "short lot, after a copy-less write: said so");

            // a write that failed wrote no file: the name is not marked
            OutLot(); WriteTried("save"); CloudedIc.KeepRes = 0; Ok(!WriteTried("save") && SgKeepWrite(false, "save", W3) == 3 && sSgNoCopy.Count == 0, "failed write, no copy: no mark");
            // the log names a late copy as a copy
            ShortLot(); SgOutWarn(Us(10), CloudedSaveGuardCore.kOutCopiedLate); Ok(Logged("full copy first, of a file written without one") && !Logged("(no copy)"), "late copy: logged as a copy");
            ShortLot(); SaveRun.Cur.sSgCopyHeld = true; Notices.Clear(); SgOutWarn(Us(10), CloudedSaveGuardCore.kOutCopiedLate); Ok(Notices.Count == 1, "late copy made for this save: the damage is still told"); SaveRun.Cur.sSgCopyHeld = false;
            // a copy that ran clears the displaced note; a failed one does not
            ShortLot(); Short("save"); sSgNoRun = true; CloudedIc.KeepRes = -1; SgKeepWrite(false, CloudedSaveGuardCore.kMove, W0); Ok(sSgNoRun, "displaced note: a failed copy keeps it");
            CloudedSaveGuardCore.Separate = true; Short("save"); Order.Clear(); Ok(KeptOld(SgKeepWrite(false, "save", W0)) && !Did().Contains("write"), "displaced note: a short lot goes to a new name, the old save is not written"); CloudedSaveGuardCore.Separate = false;
            CloudedIc.KeepRes = 1; Short("save"); SgKeepWrite(false, CloudedSaveGuardCore.kMove, W0); Ok(!sSgNoRun, "displaced note: a copy that ran clears it");
            // Save As (no old file to copy) ran the hook too
            ShortLot(); SgTarget("town2", false); Short("save"); sSgNoRun = true; CloudedIc.KeepRes = 2; SgKeepWrite(false, "save", W0); Ok(!sSgNoRun, "displaced note: a Save As clears it");
            Grave("town"); sSgNoRun = true; Ok(DiskSave("save", 1) == 0 && CloudedIc.Disk.Kept(1) && sSgNoRun, "displaced note: an urn copy does not use the hook, the note stays"); Done(); sSgNoRun = false;
            // a short check that throws before its loop keeps the known short lots: no copy, no write, at every try
            ShortLot(); Short("save"); sCbChecks.Add(null); Short("save"); Ok(!Short("save") && sSgKeepShort.Count == 1, "throwing short check: the short lot stays short");
            CloudedIc.Armed = -1; Notices.Clear(); Order.Clear(); Ok(NotOver("save"), "throwing short check: no copy, not written over"); Short("save"); Notices.Clear(); Order.Clear(); Ok(NotOver("save"), "throwing short check: and again"); sCbChecks.Clear();
            // a whole save of the name in the same world ends its mark; a damaged, failed or after-reload one does not
            RuleReset(); CloudedIc.UrnKeep = 3; sSgKeepUrn.Add(77); SgKeepWrite(false, "save", W0); Ok(sSgNoCopy.Count == 1, "mark: set");
            sSgKeepUrn.Clear(); sSgKeepOut.Add(10); sSgOutKept[10] = "|" + sSgName + "|"; SgKeepWrite(false, "save", W0); Ok(sSgNoCopy.Count == 1, "mark: kept by a save that still has a lot out");
            sSgKeepUrn.Clear(); SgKeepWrite(false, "save", W3); Ok(sSgNoCopy.Count == 1, "mark: kept by a failed write");
            SgKeepWrite(false, "save", W0); Ok(sSgNoCopy.Count == 0, "mark: gone after a whole save");
            CloudedIc.UrnKeep = 3; sSgKeepUrn.Add(77); SgKeepWrite(false, "save", W0); SgShortReset(); sSgKeepUrn.Clear(); SgKeepWrite(false, "save", W0); Ok(sSgNoCopy.Count == 1, "mark: kept over a reload");

            // a page-in that only waits is not a failed try: let go only after kShortLoads saves
            OutLot(); WaitOnly = true; bool all = true;
            for (int i = 1; i < CloudedSaveGuardCore.kShortLoads; i++) all &= WriteTried("save") && sSgOutAsked.Count == 0;
            Ok(all, "waiting lot: refused, not counted as asked");
            Ok(WriteTried("save") && sSgOutAsked.Count == 1 && !WriteTried("save"), "waiting lot: bounded, then asked once and let go");

            // (f) only an armed write forgets the unarmed question (urns, checks that threw); a new one after it is refused once again
            CloudedSaveGuardCore.Separate = true;
            // a ts3native without ops 33-35 answers -1 to them: no failed copy when no urn is missing; with one it still is
            RuleReset(); CloudedIc.OldNative = true; SgTarget("town", true); Ok(SgKeepWrite(false, "save", W0) == 0, "old native, no urn missing: the save is written");
            RuleReset(); SgTarget("town", true); sSgKeepUrn.Add(77); Ok(KeptOld(SgKeepWrite(false, "save", W0)), "old native, an urn missing: the old file is not written over"); CloudedIc.OldNative = false;
            RuleReset(); SgTarget("town", true); CloudedIc.UrnKeep = -1; Ok(KeptOld(SgKeepWrite(false, "save", W0)), "held note, the copy fails: the old file is not written over"); RuleReset();
            // a grave urn alone never refuses: written, told after the write with what was copied
            Grave("town"); CloudedIc.Strict = 9; Order.Clear(); Ok(DiskSave("save", 1) == 0 && !Did().Contains("carry12") && CloudedIc.Disk.Kept(1) && Told("A grave may be missing") && Told("town.sims3.keep-") && Notices.Count == 1, "urn alone, copy ok: written, told once with the copy's name");
            Grave("town"); CloudedIc.Disk.NoCopy = true; Ok(KeptOld(DiskSave("save", 1)) && CloudedIc.Disk.Files["town.sims3"].Contains(1) && Told("saved under a new name") && Notices.Count == 1, "urn alone, copy failed: the old save is not written, a new name, told once");
            Done();
            // with a lot out it is refused as before
            RuleReset(); SgTarget("town", true); sSgKeepUrn.Add(77); sSgKeepOut.Add(10); CloudedIc.Armed = -1; CloudedIc.Strict = 9; Ok(KeptOld(SgKeepWrite(false, "save", W0)) && CloudedIc.Strict == 1 && !Did().Contains("write") && !Told("A grave may be missing"), "urn and a lot out, not armed: refused as before");
            SgBegin(); sSgKeepUrn.Add(77); SaveRun.Cur.sSgCopyHeld = true; Ok(SgKeepWrite(false, "save", W0) == 0 && !SaveRun.Cur.sSgKeepOld && Told("A grave may be missing"), "held: the old save is safe, written, told"); SaveRun.Cur.sSgCopyHeld = false;
            // nothing left out: no grave notice
            RuleReset(); Ok(SgKeepWrite(false, "save", W0) == 0 && !Told("A grave may be missing"), "no urn: no grave notice");
            CloudedSaveGuardCore.Separate = false;
            // no separate save: a copy made here lets the save go on; without one it is written all the same, with a warning
            string file = sSgName; sSgName = "town";
            foreach (int armed in new[] { -1, 0 })
            {
                RuleReset(); sSgKeepUrn.Add(77); CloudedIc.Armed = armed; CloudedIc.CopyNow = 1; CloudedIc.KeepRes = 0; Order.Clear(); SaveRun.Cur.sSgKeepOld = false;
                Grave("town"); CloudedSaveGuardCore.Separate = false; CloudedIc.Armed = armed; Ok(DiskSave("save", 1) == 0 && CloudedIc.Disk.Kept(1) && Told("A full copy"), "no separate save, urn: copied, written, told (arm " + armed + ")"); Done();
                ShortLot(); Short("save"); Short("save"); CloudedIc.Armed = armed; CloudedIc.CopyNow = 1; Order.Clear(); Notices.Clear();
                Ok(SgKeepWrite(false, "save", W0) == 0 && Did().Contains("write") && Told("A full copy") && !Told(CloudedSaveGuardCore.kKeepFailed), "no separate save, short lot: copied now, written (arm " + armed + ")");
                Grave("town"); CloudedSaveGuardCore.Separate = false; CloudedIc.Armed = armed; CloudedIc.Disk.NoCopy = true; Ok(DiskSave("save", 1) == 0 && !SaveRun.Cur.sSgKeepOld && CloudedIc.Disk.Kept(1) && Told("the save from before was kept"), "no separate save, no copy possible: the old save renamed, written, warned (arm " + armed + ")"); Done();
            }
            CloudedIc.CopyNow = -1; sSgName = file;

            // a lot that is in with a dead Sim no live urn takes is short: copied first, warned, written
            RuleReset(); Graves.Add(10); Stuck.Add(10); SgTarget("town", true); Order.Clear(); SaveRun.Cur.sSgWrite = true; bool said = Short("save"); SaveRun.Cur.sSgWrite = false; Ok(!said && SgKeepWrite(false, "save", W0) == 0 && Did() == "carry12,notice,write,carry13" && Notices.Count > 0, "graves stuck, lot in: copied, warned, written"); Graves.Clear(); Stuck.Clear();
            // a trip with a parked urn goes, with the copy and a warning
            Grave("town"); Ok(DiskSave("travel save", 0) == 0, "parked urn: a plain trip"); sSgKeepUrn.Add(1); Ok(SgKeepWrite(true, "travel save", W0) == 0 && Told("A grave may be missing") && CloudedIc.Disk.Keeps.Count == 0, "parked urn: the trip goes with a warning, the save file untouched");
            Ok(DiskSave("save", 0) == 0 && CloudedIc.Disk.Kept(1), "parked urn: the next save over the loaded name copies first"); Done();
            // no copy possible: it goes all the same, warned
            RuleReset(); CloudedIc.Armed = 0; sSgKeepUrn.Add(77); Order.Clear(); Ok(Went(SgKeepWrite(true, "travel save", W0)) && Told("No copy of the save was made"), "no copy possible: the trip goes, warned");
            // a save with a lot out is written, with the copy
            OutLot(); SgTarget("town", true); Order.Clear(); SaveRun.Cur.sSgWrite = true; bool no = WriteTried("save"); SaveRun.Cur.sSgWrite = false; uint rr = SgKeepWrite(false, "save", W0); Ok(!no && rr == 0 && Did() == "carry12,write,carry13,notice", "out lot: written with the copy");
            RuleReset(); SgShortReset(); Reset();
        }

        // docs/1074: repair from an older page
        static void RepairCases()
        {
            Household.ActiveHousehold = new Household(); RuleReset(); SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); HhLot = false; bool was = sSaveBarrier; sSaveBarrier = false;
            SgPageInEnd(K(10, 3), -4); How.Clear(); SgRepairScan(); Ok(How.Count == 1, "repair: a refused page is tried by the scan");
            SgRepairSwitch(10); Ok(CloudedIc.Used == 1, "repair: switched to the older page");
            SgRepairSwitch(10); Ok(CloudedIc.Used == 2, "repair: the second page-in of the same load is switched too");
            SgRepairSwitch(11); Ok(CloudedIc.Used == 2, "repair: a lot with no refused page is not switched");
            Order.Clear(); Notices.Clear(); CloudedIc.Marks.Clear(); CbCheck in1 = K(10, 3); SgPageInEnd(in1, 0); SgJudge(in1, null, null, 0);
            Ok(Told("restored from an older copy") && Told("sold, destroyed or taken") && sSgShort.Count == 1 && sSgShort[0].Older && !CloudedIc.Marks.Contains("+10") && !CloudedIc.Marks.Contains("-10"), "repair: the damaged page is kept, the lot not judged by the newest census");
            How.Clear(); SgPageInEnd(K(10, 3), -4); SgRepairScan(); Ok(How.Count == 0, "repair: one try per lot and session");

            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); HhLot = true; sSaveBarrier = false; CloudedIc.Used = 0; Notices.Clear(); How.Clear();
            SgPageInEnd(K(10, 3), -4); SgRepairScan(); SgRepairSwitch(10);
            Ok(How.Count == 0 && CloudedIc.Used == 0 && Told("not restored automatically"), "repair: a household lot only gets a notice");
            HhLot = false;

            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Older = -2; Notices.Clear();
            SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); Ok(Told("no older copy") && !sSgFromOlder.ContainsKey(10), "repair: no older page is said");
            sSgRepair[10] = false; Notices.Clear(); SgRepairSwitch(10); Ok(!Told("no older copy"), "repair: no older page is said once per lot");
            CloudedIc.Older = 4; SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); HhLot = true; CloudedIc.Cur = -4; CloudedIc.Used = 0; Notices.Clear(); How.Clear();
            SgPageInEnd(K(10, 3), -4); SgRepairScan(); Ok(How.Count == 0 && CloudedIc.Used == 0 && !Told("damaged lot"), "repair: an unreadable page is not passed over nor called damaged");
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); HhLot = false; CloudedIc.Used = 0; SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); Ok(CloudedIc.Used == 0, "repair: a page not read as damaged is not passed over at page-in");
            HhLot = false; CloudedIc.Cur = -3;
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); sSaveBarrier = false; How.Clear(); SgPageInEnd(K(10, 3), -25); SgRepairScan(); Ok(How.Count == 1, "repair: -25 is tried too");
            Notices.Clear(); SgRepairSwitch(10); SgPageInEnd(K(10, 3), -21); Ok(Told("not everything on it") && Told("sold, destroyed or taken"), "repair: a short older load is said");
            sSgRepair[10] = false; CloudedIc.Older = -2; Notices.Clear(); SgRepairSwitch(10); Ok(!Told("no older copy"), "repair: no 'no older copy' after a part load"); CloudedIc.Older = 4;
            CloudedIc.Doubt = 1; SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); Notices.Clear(); SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); SgPageInEnd(K(10, 3), 0); Ok(Told("may appear twice"), "repair: an unknown object list is said"); CloudedIc.Doubt = 0;
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); Notices.Clear(); SgPageInEnd(K(10, 3), -20); Ok(Told("could not be restored"), "repair: a failed older load is said");
            foreach (int wait in new int[] { -7, -6 })
            {
                SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); sSaveBarrier = false; Notices.Clear(); How.Clear(); SgPageInEnd(K(10, 3), wait);
                sCbBackoff[10] = long.MaxValue; SgRepairScan(); bool held = How.Count == 0; sCbBackoff.Clear(); SgRepairScan();
                Ok(!Told("could not be restored") && held && How.Count == 1, "repair: rc " + wait + " is a wait, tried again after the backoff");
                SgBackoff(10); for (int i = 0; i < 4; i++) { SgRepairSwitch(10); Refused(wait); }
                bool quiet = !Told("could not be restored"); SgRepairSwitch(10); Refused(wait); bool said = Told("could not be restored"); Notices.Clear();
                SgRepairSwitch(10); Refused(wait); Ok(quiet && said && !Told("could not be restored") && !sSgRepair[10], "repair: rc " + wait + " that stays is said once, still retried");
                SgRepairSwitch(10); SgPageInEnd(K(10, 3), 0); Ok(Told("restored from an older copy"), "repair: a later success after rc " + wait + " corrects the notice");
            }
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Used = 0; Notices.Clear(); How.Clear();
            sSaveBarrier = true; SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); SgPageInEnd(K(10, 3), -4); SgRepairScan();
            Ok(CloudedIc.Used == 0 && How.Count == 0 && !Told("damaged lot") && !Told("older cop"), "repair: not inside a save");
            sSaveBarrier = false; SgRepairScan(); SgRepairSwitch(10); Ok(How.Count == 1 && CloudedIc.Used == 1, "repair: after the save the scan tries it");
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Used = 0; SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); Notices.Clear();
            Refused(-4); How.Clear(); sCbBackoff.Clear(); SgRepairScan(); Ok(How.Count == 1 && !Told("could not be restored"), "repair: an older page locked at the load is retried");
            for (int i = 0; i < 10; i++) { SgRepairSwitch(10); Refused(-4); } Ok(Told("could not be restored") && CloudedIc.Used == 7, "repair: the locked retry has a limit");
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Used = 0; CloudedIc.Older = -4; SgPageInEnd(K(10, 3), -4); Notices.Clear();
            SgRepairSwitch(10); How.Clear(); SgRepairScan(); Ok(How.Count == 1 && !Told("damaged lot"), "repair: an older page locked at the switch is retried");
            for (int i = 0; i < 10; i++) { SgRepairSwitch(10); SgBackoff(10); } Ok(Told("could not be restored") && !Told("no older copy"), "repair: a page that stays locked is not called missing");
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Any = 4; SgPageInEnd(K(10, 3), -4); Notices.Clear();
            for (int i = 0; i < 7; i++) { SgRepairSwitch(10); SgBackoff(10); } Ok(sSgFromOlder.ContainsKey(10) && !Told("could not be restored"), "repair: the readable older page is used after the limit"); CloudedIc.Any = -4;
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); SgPageInEnd(K(10, 3), -4); Notices.Clear(); sCbBackoff[10] = long.MaxValue;
            for (int i = 0; i < 10; i++) { SgRepairSwitch(10); SgBackoff(10); } Ok(!Told("could not be restored") && !sSgRepairTries.ContainsKey(10), "repair: a refusal inside the backoff is no try"); sCbBackoff.Clear(); CloudedIc.Older = 4;
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Older = -4; SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); SgBackoff(10); Notices.Clear(); How.Clear(); CloudedIc.Cur = -4;
            SgRepairScan(); bool again = !sSgRepair[10] && CbBackedOff(10); CloudedIc.Cur = -3; sCbBackoff.Clear(); SgRepairScan(); Ok(again && How.Count == 1, "repair: a current page locked at a retry is tried again");
            CloudedIc.Cur = -4; Rows.Add(10); sSgRepair[10] = false; for (int i = 0; i < 10; i++) { sCbBackoff.Clear(); SgRepairScan(); } Ok(Told("could not be restored") && sSgRepair[10], "repair: a current page that stays locked is said"); sCbBackoff.Clear(); CloudedIc.Cur = -3; CloudedIc.Older = 4;
            // settle lag: rc -7 every frame with no backoff (CbPageIn's SettleWait) is no try and no wait
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; CloudedIc.Older = 4; SgPageInEnd(K(10, 3), -4); Notices.Clear(); sCbBackoff.Clear();
            for (int i = 0; i < 60; i++) { SgRepairSwitch(10); SgPageInEnd(K(10, 3), -7); } Ok(!Told("could not be restored"), "repair: lag frames are no wait");
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Older = -4; CloudedIc.Any = 4; SgPageInEnd(K(10, 3), -4); Notices.Clear();
            for (int i = 0; i < 60; i++) { SgRepairSwitch(10); SgPageInEnd(K(10, 3), -7); } Ok(!sSgFromOlder.ContainsKey(10) && !Told("could not be restored"), "repair: lag frames do not use up the locked page's tries"); CloudedIc.Any = -4; CloudedIc.Older = 4;
            // a repair waiting at -6 with no try yet, then its current page locked: kept
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); Refused(-6); CloudedIc.Cur = -4; sCbBackoff.Clear(); SgRepairScan();
            Ok(!sSgRepair[10] && CbBackedOff(10), "repair: a waiting repair survives a locked current page");
            // said once: a wait that reaches the limit, then a final failure
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; SgPageInEnd(K(10, 3), -4); Notices.Clear(); sCbBackoff.Clear();
            for (int i = 0; i < 6; i++) { SgRepairSwitch(10); Refused(-6); } SgRepairSwitch(10); Refused(-20);
            Ok(Notices.FindAll(n => n.Contains("could not be restored")).Count == 1, "repair: the failure is said once");
            SgRepairSwitch(10); sSgFromOlder[10] = true; SgPageInEnd(K(10, 3), 0); Ok(Told("restored from an older copy"), "repair: restored is still said after the failure");
            // an older page loaded at page-in (the newest stayed locked past the hold) is said once per lot; never for a repair or a current page
            SgShortReset(); Notices.Clear(); CloudedIc.OlderIn = 0; SgOlderSaid(10, 0); CloudedIc.OlderIn = 1; SgOlderSaid(10, -8); Ok(Notices.Count == 0, "older: a current page or a failed page-in is not told");
            SgOlderSaid(10, -21); SgOlderSaid(10, 0); Ok(Notices.Count == 1 && Told("older copy of this lot"), "older: said once per lot");
            SgShortReset(); Notices.Clear(); sSgFromOlder[10] = true; SgOlderSaid(10, 0); Ok(Notices.Count == 0, "older: a repair has its own notices"); SgShortReset(); CloudedIc.OlderIn = 0;
            // the older page's tries used up: a locked current page still has its own waits
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; CloudedIc.Older = -4; SgPageInEnd(K(10, 3), -4); Notices.Clear();
            for (int i = 0; i < 6; i++) { SgRepairSwitch(10); SgBackoff(10); } CloudedIc.Cur = -4; sCbBackoff.Clear(); SgRepairScan();
            Ok(!sSgRepair[10] && CbBackedOff(10) && !Told("could not be restored"), "repair: separate counts for the two locked pages"); CloudedIc.Older = 4;
            // no active household, or a household Sim passing by: the only try is kept and the lot is repaired once that is over
            foreach (bool noHh in new[] { true, false })
            {
                SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; SgPageInEnd(K(10, 3), -4); Notices.Clear(); How.Clear(); sCbBackoff.Clear();
                if (noHh) { Household.ActiveHousehold = null; HhLot = true; } else SimOn = true;
                SgRepairScan(); bool waited = How.Count == 0 && !sSgRepair[10] && !Told("not restored automatically");
                Household.ActiveHousehold = new Household(); HhLot = false; SimOn = false; sSgRepairHeld.Clear(); SgRepairScan();
                Ok(waited && How.Count == 1, "repair: a passing state does not use up the try, " + (noHh ? "no household" : "Sim on the lot"));
            }
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; SgPageInEnd(K(10, 3), -4); Notices.Clear(); How.Clear(); sCbBackoff.Clear();
            SimHome = true; SgRepairScan(); SimHome = false;
            Ok(How.Count == 0 && sSgRepair[10] && Told("not restored automatically"), "repair: an exempt resident keeps the lot, with the notice");
            // the older page lists more than loaded (native -21, the row ends): the next save warns and copies, never refuses
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10);
            CbCheck part = K(10, 30); Count = 3; CloudedIc.Marks.Clear(); SgPageInEnd(part, -21); sCbChecks.Add(part); SgJudge(part, null, null, 0);
            Ok(!SgRefuse(false, "save") && sSgShort.Count == 1 && CloudedIc.Marks.Contains("+10") && !CloudedIc.Marks.Contains("-10"), "repair: a short older load is warned at the next save, not refused");
            // the lot was half loaded before the repair: the older load's warning outlives that mark
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); sSgPartial[10] = 1;
            SgPageInEnd(K(10, 30), -21); Ok(!sSgPartial.ContainsKey(10) && sSgShort.Count == 1, "repair: a half loaded lot keeps the older load's warning");
            // the older page loads only in part: the retry loads it again, also inside a save, and no save is refused
            foreach (int half in new int[] { -20, -99 })
            {
                SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; OnLot = 3; SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); Notices.Clear();
                CbCheck h = K(10, 30); SgPageInEnd(h, half); CloudedIc.Used = 0; SgRepairSwitch(10); sSaveBarrier = true; SgRepairSwitch(10); sSaveBarrier = false;
                Ok(CloudedIc.Used == 2 && Told("not everything on it"), "repair: a partly loaded older page is loaded again, rc " + half);
                Ok(!SgRefuse(false, "save") && !SgRefuse(false, "save") && sSgShort.Count == 1 && sSgShort[0].Older, "repair: a partly loaded older page never refuses a save, rc " + half);
            }
            // the newest page in part, then found damaged; the older load is refused with nothing loaded: the real short entry stays
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; OnLot = 3; SgPageInEnd(K(10, 3), -20); SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); Notices.Clear(); SgPageInEnd(K(10, 3), -6);
            Ok(sSgShort.Count == 1 && !sSgShort[0].Older && !Told("not everything on it") && !sSgFromOlder.ContainsKey(10), "repair: a refused older load keeps the newest page's short entry");
            // the older page then loads in part: said once, and a refused retry of it keeps its entry
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; OnLot = 3; SgPageInEnd(K(10, 3), -20); SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); Notices.Clear(); SgPageInEnd(K(10, 30), -20);
            Ok(Told("not everything on it"), "repair: an older half after a newest half is said");
            SgRepairSwitch(10); Notices.Clear(); SgPageInEnd(K(10, 3), -6);
            Ok(sSgShort.Count == 1 && sSgShort[0].Older && !Told("not everything on it") && sSgFromOlder.ContainsKey(10), "repair: a refused retry keeps the older half");
            // a whole repair no save has met: the first save copies first, then writes
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10); SgPageInEnd(K(10, 3), 0);
            Ok(!SgRefuse(false, "save") && sSgKeepShort.Count == 1, "repair: the first save after a whole repair makes a full copy");
            Notices.Clear(); SgKeepWrite(false, "save", W0);
            Ok(Told("restored from an older saved version") && Told("A full copy of your save is made first") && !Told("missing or doubled"), "repair: a whole repair is not told as damage at the save");
            // a save between the repair and its check judges the waiting check first: the check is still not judged by the newest census
            SgShortReset(); Reset(); sSaveBarrier = false; Rows.Add(10); CloudedIc.Cur = -3; SgPageInEnd(K(10, 3), -4); SgRepairSwitch(10);
            CbCheck older = K(10, 30); Count = 3; SgPageInEnd(older, 0); sCbChecks.Add(older); CloudedIc.Marks.Clear(); SgRefuse(false, "save"); SgJudge(older, null, null, 0);
            Ok(sSgShort.Count == 1 && CloudedIc.Marks.Count == 0, "repair: a save before the check leaves it not judged");
            CloudedIc.Cur = -3; sSaveBarrier = was; SgShortReset(); Reset();
        }

        // a page-in CbPageIn counts as failed: its end, then the backoff
        static void Refused(int rc) { SgPageInEnd(K(10, 3), rc); SgBackoff(10); }

        public static int Main()
        {
            Core(); RepairCases(); Throwing(); SavedIds(); Game(); KeepCases(); RuleCases(); ListCases(); AsideCases(); ReleaseSettings(); BackstopCases(); GoneCases(); UrnSaveThrough(); UrnRule();
            Console.WriteLine("saveguard " + (sN - sBad) + "/" + sN + " ok");
            return sBad == 0 ? 0 : 1;
        }
    }
}
