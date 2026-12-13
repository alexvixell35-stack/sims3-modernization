// Runs the real CloudedSaveGuard.cs and CloudedSaveGuardCore.cs on a model world; everything else of Fixes is a stub.
using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Sims3.SimIFace
{
    public struct ObjectGuid { public ulong Value; public ObjectGuid(ulong v) { Value = v; } }
    public static class Simulator { public static void Sleep(uint n) { } }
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
namespace Sims3.Gameplay.Core
{
    public class Lot { public ulong LotId; }
    public static class LotManager { public static ulong None; public static Lot GetLot(ulong id) { return id == None ? null : new Lot { LotId = id }; } }
}

namespace Ts3Fixes
{
    static class Instantiator { public static bool kCloudedSaveRefuseShort; }

    static class CloudedIc
    {
        public static int Count() { return Fixes.Rows.Count; }
        public static bool Skip; public static int Reserve(int op, uint lo, uint hi) { return op == 15 && Skip ? 1 : 0; }
        public static int LotCount(uint lo, uint hi) { if (Fixes.LineThrows) throw new InvalidOperationException(); return Fixes.OnLot; }
        public static ulong Id(int i) { return Fixes.Rows[i]; }
        public static int PagedState(uint lo, uint hi) { return Fixes.Paged.Contains(((ulong)hi << 32) | lo) ? (int)CloudedCore.kFlagPaged : 0; }
    }

    public static partial class Fixes
    {
        // ---- the model ----
        public static Dictionary<ulong, bool> Alive = new Dictionary<ulong, bool>();
        public static Dictionary<ulong, GameObject> Kept = new Dictionary<ulong, GameObject>();
        public static List<ulong> Rows = new List<ulong>(), Paged = new List<ulong>();
        static List<string> Live = new List<string>(), Log = new List<string>(), How = new List<string>();
        static List<ulong> Def = new List<ulong>(), Merged = new List<ulong>(), Drop = new List<ulong>(), Exempt = new List<ulong>();
        public static int OnLot; public static bool IdsThrow, LineThrows;
        static Dictionary<ulong, bool> sCbHhBorn = new Dictionary<ulong, bool>();
        static bool Complete, On, Throws, StationNull; static int PageInAfter, Count;

        // ---- stubs ----
        class CbCheck { public int Rc; public ulong Id; public long N; public uint C, Flags; public string Why = "test"; public bool Defer; }
        static Dictionary<ulong, long> sCbBackoff = new Dictionary<ulong, long>();
        static bool CbBackedOff(ulong id) { long t; return sCbBackoff.TryGetValue(id, out t) && CbNowUs() < t; }
        static Dictionary<ulong, string> sRcDropEnd = new Dictionary<ulong, string>();
        static long RcSinceFlushUs(ulong id) { return sRcDropEnd.ContainsKey(id) ? 7000 : long.MaxValue; }
        class CbLotState { public int Count; public uint Census; }
        class RcLot { public List<string> Census; }
        static bool sSaveBarrier, sCarryRedo;
        static int AliveN; static void SbAlive() { AliveN++; }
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
        static string Unjudged() { List<string> r = Diag.FindAll(l => l.StartsWith("save-guard: not judged by id ")); Diag.Clear(); return string.Join("|", r.ToArray()); }
        static bool ShortcutOn(string s) { return On; }
        static bool ScOn() { return Complete; }
        static bool CslNative() { return true; }
        static bool CslDeferred(ulong id) { return Def.Contains(id); }
        static readonly List<ulong> Back = new List<ulong>();   // lots whose released dead Sims were asked back
        static void CiLotIn(ulong id, int rc) { Back.Add(id); }
        static long CbNowUs() { return DateTime.UtcNow.Ticks / 10; }
        static int CbIndex(ulong id) { return Rows.IndexOf(id); }
        static void In(string how, ulong id) { How.Add(how); if (--PageInAfter <= 0) Rows.Remove(id); }
        static void RcSavePageInLot(ulong id) { In("rc", id); }
        static bool CbPageIn(ulong id, string why) { if (sSgLastTry != 0) { How.Add("last" + (sSgLastTry == id ? id : 0)); Rows.Remove(id); return true; } In("cb", id); return true; }
        static List<string> RcCensus(ulong id, List<ulong> ids)
        {
            if (Throws) throw new InvalidOperationException();
            ulong v;
            if (ids != null) foreach (string s in Live) if (CloudedSaveGuardCore.Id(s, out v)) ids.Add(v);
            return new List<string>(Live);
        }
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

        // ---- checks ----
        static int sBad, sN;
        static void Ok(bool b, string what) { sN++; if (!b) { sBad++; Console.WriteLine("FAIL " + what); } }
        static string L(ulong id, string cls) { return RecloudCore.CensusLine(id, cls); }
        static List<string> Ls(params string[] s) { return new List<string>(s); }
        static List<ulong> Us(params ulong[] s) { return new List<ulong>(s); }
        static bool Logged(string part) { return Log.Exists(l => l.Contains(part)); }

        static void Reset()
        {
            Alive.Clear(); Kept.Clear(); Rows.Clear(); Paged.Clear(); Live = new List<string>(); Log.Clear(); Diag.Clear(); Classes = 1; How.Clear(); Def.Clear(); Merged.Clear(); Drop.Clear(); Exempt.Clear();
            Complete = On = sSaveBarrier = true; Throws = StationNull = sCarryRedo = sSgOff = sSgFailIn = false; PageInAfter = 0; Count = Delta = TreeN = LeftN = 0; Sail = null; sSgSaved = null;
            sCarry.Clear(); sCbChecks.Clear(); sRcLots.Clear(); sCbMarkIds.Clear(); sCbMarkClasses.Clear(); sCbKept.Clear();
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
            Ok(CloudedSaveGuardCore.Refuses(true, false, false, false, false) && !CloudedSaveGuardCore.Refuses(false, false, false, false, true) && !CloudedSaveGuardCore.Refuses(true, true, false, false, true) && !CloudedSaveGuardCore.Refuses(true, false, true, false, true), "refuses");
            Ok(!CloudedSaveGuardCore.Refuses(true, false, false, true, false) && CloudedSaveGuardCore.Refuses(true, false, false, true, true), "asked before: only the setting refuses again");
            Ok(CloudedSaveGuardCore.Kind(Ls("A.B", "Sims3.Gameplay.Visa.MovingWorldUtil.SaveGameForWorldMove")) == CloudedSaveGuardCore.kMove && CloudedSaveGuardCore.Kind(Ls("X.Passport.SaveWhenModalExits")) == CloudedSaveGuardCore.kBackground
                && CloudedSaveGuardCore.Kind(Ls("Sims3.Gameplay.Core.AutoSave.Simulate")) == CloudedSaveGuardCore.kBackground && CloudedSaveGuardCore.Kind(Ls("A.B")) == "save", "kind");
            Ok(CloudedSaveGuardCore.Ignored(true, "save") && CloudedSaveGuardCore.Ignored(false, CloudedSaveGuardCore.kMove) && !CloudedSaveGuardCore.Ignored(false, CloudedSaveGuardCore.kBackground) && !CloudedSaveGuardCore.Ignored(false, "save"), "ignored");
            Ok(CloudedSaveGuardCore.Partial(-20, 1) && CloudedSaveGuardCore.Partial(-99, 1) && !CloudedSaveGuardCore.Partial(-20, 0) && !CloudedSaveGuardCore.Partial(-7, 1), "partial");
            Ok(CloudedSaveGuardCore.Reason(true, false, false, true, 0) == "page-in not started, only the earlier save holds it" && CloudedSaveGuardCore.Reason(false, false, false, false, -7) == "no Lot object rc=-7" && CloudedSaveGuardCore.Reason(true, true, false, false, -7).StartsWith("household"), "reason");
            Ok(CloudedSaveGuardCore.BesideLost(Ls(L(8, "A"), L(9, "Z")), src, Us(1, 2, 3), o => false).Count == 1, "beside: a dropped twin is no loss");
            Ok(CloudedSaveGuardCore.Doubled(src, Ls(L(8, "A")), Ls(L(1, "A"), L(8, "A"), L(9, "A"), L(10, "A"), L(3, "B"), L(11, "Q"))).Count == 1, "doubled: not the replacement, the one beside or another class");
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static string SaveWhenModalExits() { string k = SgSaveKind(); return k + ""; }

        static CbCheck K(ulong id, long n) { return new CbCheck { Id = id, N = n, C = 1 }; }

        static void Game()
        {
            List<string> src = Ls(L(1, "A"), L(2, "B"), L(3, "C"));
            // SgOut
            Reset(); Rows.AddRange(Us(10, 11, 12)); Def.Add(10); sCarry[11] = true;
            Ok(SgOut().Count == 2 && !SgOut().Contains(11), "SgOut: all but the carried one");
            sSgOff = true; Ok(SgOut().Count == 1 && SgOut()[0] == 10, "SgOut: guard off = deferred only");
            // SgRetry: both ways in, until the lot is in
            Reset(); Rows.Add(10); sRcLots[10] = new RcLot { Census = src }; PageInAfter = 2;
            List<ulong> paged = new List<ulong>();
            Ok(SgRetry(false, paged) == 1 && Rows.Count == 0 && string.Join(",", How.ToArray()) == "rc,cb" && paged.Contains(10), "SgRetry: " + string.Join(",", How.ToArray()));
            Reset(); Rows.Add(10); PageInAfter = 1000; sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs + 200;
            Ok(SgRetry(false, paged) == 0 && How.Count >= 1 && SgOut().Count == 1, "SgRetry: ceiling, at least one attempt");
            Ok(AliveN >= How.Count && AliveN > 0, "SgRetry: every attempt refreshes the save gate");
            // re-cloud: same count, other object = refused, at every save
            Reset(); CbCheck k = K(10, 3); Live = Ls(L(1, "A"), L(2, "B"), L(9, "X"));
            SgJudge(k, src, null, 0);
            Ok(SgRefuse(false, "save") && Logged("lot=0x000000000000000A lost=1 source=3 first " + L(3, "C")) && Logged("save refused"), "short re-clouded lot refused");
            SgBegin(); Ok(SgRefuse(false, "save"), "second save refused too");
            // what leaves later does not count, the lot heals when the lost one is replaced
            Live = Ls(L(1, "A"), L(8, "C")); SgBegin(); Ok(!SgRefuse(false, "save") && sSgShort.Count == 0, "replaced later = whole; a later loss never refuses");
            SgJudge(k, src, null, 0); Ok(sSgShort.Count == 1, "short again"); SgShortReset(); Ok(!SgRefuse(false, "save"), "world quit clears");
            // two lots, the first in the list whole-hearted short, the second household
            Reset(); Exempt.Add(10); SgJudge(K(10, 3), src, null, 0);
            Ok(!SgRefuse(false, "save") && Logged("household or unknown scope: not refused"), "household / unknown scope only logs");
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
            // town move: long retry, never refused; background save: refused, the question stays open
            Reset(); Rows.Add(10); PageInAfter = 1; sSgMove = true; sSgT0 = Environment.TickCount - CloudedCore.kSaveRetryMs - 500; How.Clear();
            Ok(SgRetry(false, new List<ulong>()) == 1, "town move: the retry of a travel save"); sSgMove = false;
            Reset(); Instantiator.kCloudedSaveRefuseShort = false; SgJudge(K(10, 3), src, null, 0);
            Ok(!SgRefuse(false, CloudedSaveGuardCore.kMove) && SgRefuse(false, CloudedSaveGuardCore.kBackground), "town move written, background save refused");
            SgBegin(); Ok(SgRefuse(false, "save"), "the player's save is still asked"); SgBegin(); Ok(!SgRefuse(false, "save"), "asked once");
            Ok(SgSaveKind() == "save" && SaveWhenModalExits() == CloudedSaveGuardCore.kBackground, "kind by the call stack");
            // objects beside the page
            Reset(); Live = Ls(L(20, "Stone")); SgBesideNote(10); Live = new List<string>(src); Live.Add(L(20, "Stone")); SgJudge(K(10, 3), src, null, 0);
            Ok(sSgShort.Count == 0 && !Logged("doubled"), "beside: all there");
            Live = new List<string>(src); Live.Add(L(30, "A")); SgJudge(K(10, 3), src, null, 0);
            Ok(sSgShort.Count == 1 && Logged("doubled=1 beside=1 first " + L(30, "A")) && SgRefuse(false, "save") && Logged("beside-lost=1"), "beside: lost and doubled");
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
            // a check still waiting gets CbFinish's corrections; CbFinish's own state already has them
            for (int i = 0; i < 3; i++)
            {
                Reset(); Count = 2; if (i == 0) Delta = 1; else if (i == 1) TreeN = 1; else LeftN = 1;
                sCbChecks.Add(K(10, 3)); Ok(!SgRefuse(false, "save") && (i != 0 || Delta == 1), "waiting check: correction " + i + " counts, the pass delta stays for CbFinish");
            }
            Reset(); Delta = 1; SgJudge(K(10, 3), null, new CbLotState { Count = 2 }, 0); Ok(sSgShort.Count == 1, "CbFinish's state is not corrected again");
            // a reloaded re-cloud row
            SgShortReset(); Count = 5; sSgSaved = new Dictionary<ulong, List<string>>(); sSgSaved[10] = src; SgJudge(k, null, null, 0); Ok(sSgShort.Count == 1, "saved census of a re-cloud row");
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
            for (int i = 0; i < 2; i++) { SgBegin(); int c0 = sC[9333]; Ok(!SgRefuse(false, "save") && sC[9333] == c0 + 1 && Log.Count == i + 1 && Logged("refused before: written as it is"), "once: later save " + i + " writes, logs and counts"); }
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
            Exempt.Add(10); SgJudge(K(10, 3), src, null, 0); SgRefuse(false, "save"); SgBegin(); Exempt.Clear(); Ok(SgRefuse(false, "save"), "once: a lot that was only logged is still refused once");
            // load line
            Reset(); SgLoadLine(); Ok(Log.Count == 1 && Logged("kCloudedSaveRefuseShort=1 "), "only the setting when save-complete is on");
            Log.Clear(); Instantiator.kCloudedSaveRefuseShort = false; SgLoadLine(); Ok(Logged("kCloudedSaveRefuseShort=0 "), "setting off is logged too");
            Complete = false; SgLoadLine(); Ok(Logged("ERROR kCloudedSaveComplete is OFF"), "load line when off");
            Log.Clear(); On = false; SgLoadLine(); Ok(Log.Count == 0, "no load line without clouding");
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
            // never complete: bounded loads, one last line, the save tries again and is refused
            open(); for (int i = 0; i < 8; i++) { if (i < 6 && sSgPartial.ContainsKey(10) && sCbBackoff[10] != long.MaxValue) sCbBackoff.Clear(); PageIn(page, 0); }
            Ok(sC[9336] == c6 + 1 + CloudedSaveGuardCore.kShortLoads && Lines("FAIL page-in short") == CloudedSaveGuardCore.kShortLoads && Lines("ERROR short page-in not repaired lot=0x000000000000000A found=1 stored=22 loads=4") == 1 && sC[9338] == c8 + 1, "short for good: " + (sC[9336] - c6 - 1) + " loads, one last line");
            sCbBackoff[11] = long.MaxValue; Ok(SgWait(10) && !SgWait(11) && Rows.Contains(10) && Live.Count == 1, "short for good: still marked, still out");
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

        public static int Main()
        {
            Core(); Game();
            Console.WriteLine("saveguard " + (sN - sBad) + "/" + sN + " ok");
            return sBad == 0 ? 0 : 1;
        }
    }
}
