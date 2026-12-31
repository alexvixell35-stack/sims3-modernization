using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // cloudedsaveload (docs/370 10.1 + §10.2; tuning kCloudedSaveLoad, off; native [Clouded] SaveLoad, default 0). A save load defers
    // the community lots and vacant homes of the newest defer list of that world (native thunk, CL_SLDEF rows of the born set) and
    // binds them at page-in.
    // - EndLoadObjects pre-hook: no deferred lot = EA's body. List for another game or clock, or the switch off: every deferred
    //   lot pages in right there through the still-live reader (DeferLoadNow), then EA's body: a vanilla load. Else hold: reader
    //   objects that are script logic with no proxy (the deferred lots' objects) and the script object groups that attach them
    //   wait; every other object post-loads now in EA's order; the reader statics are stashed and nulled (never disposed).
    // - Page-in (CbPageIn, CL_SLDEF row): statics restored; native binds the lot's rows; the bound objects post-load in save-index order,
    //   then each held group whose objects are all bound; statics nulled again. The last deferred lot post-loads the leftovers and
    //   disposes the stash.
    // - SaveGame / SaveTravel (the save barrier, CloudedSaveBarrier.cs, pages them in during its settle): every deferred lot pages in first (retried; never refused: a failure is logged and counted
    //   and the save goes on), then the defer list for the next load is staged (native writes it after a successful save).
    // Household lots (home, property), the active lot, lots near household or selected Sims or the camera, lots with a Sim, an owner
    // or an outside Sim / script reference are never listed (CloudedCore.Decide; unknown = not listed). A defer list is per world key
    // and carries the game guid and clock of its save: any other save of that world takes the load-now path (vanilla).
    public static partial class Fixes
    {
        sealed class CslRefEq : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) { return ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
        }

        const BindingFlags kCslStatic = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static FieldInfo sCslReaderF, sCslTasksF, sCslNativeF, sCslTablesF;
        static object sCslReader, sCslTasks, sCslNative;               // stash of ScriptCore.LoadSaveManager's load statics
        static readonly Dictionary<int, bool> sCslHeld = new Dictionary<int, bool>();   // held save index -> group
        static Dictionary<object, int> sCslIndex;                       // held object -> save index
        static CslGroupIndex sCslGi;                                    // docs/389 S4: held object -> waiting groups, per-group unresolved count
        static int sCslCostLines;

        static bool sCslHooked;

        static void ApplyCloudedSaveLoad()
        {
            // the save pre-step rides cloudedborn's CbSaveHook (one patch per EA save method); both are needed to arm
            sCslHooked = sCbSaveHooked && Patch(typeof(ScriptCore.LoadSaveManager), "EndLoadObjects", Type.EmptyTypes, typeof(CslHooks), "EndLoadHook", "EndLoadOrig");
            // armed in ApplyCloudedSaveLoadTuned: here the switches still hold their C# defaults (apply-tuning-gate)
        }

        // after the tuning loader (Fixes.ApplyTuned, app startup): the first save load of a session is armed with the tuned switches
        internal static void ApplyCloudedSaveLoadTuned()
        {
            CslArm();
            if (Instantiator.kCloudedSaveLoad) TunedLog("kCloudedSaveLoad", sCslHooked && CslNative(), "save-load deferral armed (EndLoadObjects + save hooks, native IC >= 5)");
        }

        // native defers a save load's lots only while armed: all three hooks in and both switches on (re-armed at every world
        // load, quit and save, so a runtime switch change counts from the next load)
        // the save-load ICs exist from CL_IC_VERSION 5 (an older ts3native has none: never call them)
        static bool CslNative() { return CbLive() && CloudedIc.Version() >= 5; }

        // a row of the born set deferred on this save load (native session word, CL_SLDEF 0x400 of Expect what 4)
        static bool CslDeferred(ulong id) { try { return CslNative() && (CloudedIc.Expect(Lo(id), Hi(id), 4) & 0x400u) != 0; } catch (Exception) { return false; } }

        static void CslArm()
        {
            try { if (CslNative()) CloudedIc.DeferStage(3, sCslHooked && CslFields() && ShortcutOn("cloudedsaveload") && ShortcutOn("cloudedborn") ? 1u : 0u, 0, 0, 0, 0); }
            catch (Exception) { }
        }

        static int CslDeferCount() { try { return CslNative() ? CloudedIc.DeferCount() : -1; } catch (Exception) { return -1; } }

        static bool CslFields()
        {
            if (sCslTablesF != null) return true;
            Type t = typeof(ScriptCore.LoadSaveManager);
            sCslReaderF = t.GetField("mObjectGroupReader", kCslStatic);
            sCslTasksF = t.GetField("sTaskStates", kCslStatic);
            sCslNativeF = t.GetField("sNativeReader", kCslStatic);
            sCslTablesF = typeof(ScriptCore.PersistReader).GetField("mObjectTables", BindingFlags.Instance | BindingFlags.NonPublic);
            return sCslReaderF != null && sCslTasksF != null && sCslNativeF != null && sCslTablesF != null;
        }

        // ---- docs/370 sec. 233: rows without a reader (this block runs on a model in tools/selftest/cslreader) ----
        // lots kept as they are, with the number of their saved objects found on them. Session only: CbEnsureHeld keeps them from a re-cloud.
        static readonly Dictionary<ulong, int> sCslNoReader = new Dictionary<ulong, int>();

        // a deferred row whose saved objects are already on the lot while the load's reader is gone: a page-in would load every object
        // a second time and bind none. The row ends as loaded, nothing is read. An empty lot still loads (its first copy).
        // Only when all of them are there: with a part, or an unknown count (native before 19), the lot is half loaded and stays out, so saves
        // are refused; the save guard decides whether the rest may load beside it (SgHold).
        static bool CslKeepLoaded(ulong id, string why)
        {
            if (sCslReader != null || CloudedIc.Version() < 17 || !CslDeferred(id)) return false;   // DeferRow 4: IC 17
            uint on = CloudedIc.DeferRow(Lo(id), Hi(id), 4);
            if (on == 0 || on == uint.MaxValue) return false;
            uint all = CloudedIc.Version() < 19 ? uint.MaxValue : CloudedIc.DeferRow(Lo(id), Hi(id), 5);
            if (on != all)
            {
                if (!sSgPartial.ContainsKey(id))
                {
                    sSgPartial[id] = 1;
                    DiagLine("cloudedsaveload: ERROR lot half loaded, no reader left lot=0x" + id.ToString("X16") + " why=" + why + " saved objects on it " + on + " of " + (all == uint.MaxValue ? "?" : all.ToString()) + " (counts as out, saves are refused)");
                }
                return false;
            }
            SgNoScript(id, "kept without the load's reader");   // whatever brought them (a blind page-in that ended -20 / -22 too): nothing shows that their scripts were bound
            sCslNoReader[id] = (int)on;
            sCbEnsureHeld[id] = CloudedCore.kEnsureUnbound;   // EA's ensure step only once its objects are known ready
            CloudedIc.Done(Lo(id), Hi(id), 0, 1);
            DiagLine("cloudedsaveload: ERROR lot kept as loaded, no reader left lot=0x" + id.ToString("X16") + " why=" + why + " saved objects on it " + on + " of " + all + " (no second copy, not unloaded again)");
            sCbSettle.Remove(id); sCbFails.Remove(id); sCbBackoff.Remove(id); SpiCancel(id);
            try { SgPagedIn(id); } catch (Exception x) { SgThrew(id, "kept as loaded", x); }
            return true;
        }

        // after a page-in (blind = a deferred row that had no reader): its objects are in without their saved scripts. They are never started
        // or unloaded again, and no save writes them. A lot saved without objects loses nothing.
        static void CslBlindIn(ulong id, bool blind, int rc)
        {
            if (!blind || !(rc == 0 || rc == -21) || CloudedIc.DeferRow(Lo(id), Hi(id), 0) == 0) return;
            sCslNoReader[id] = 0;
            SgNoScript(id, "paged in without the load's reader");
        }

        // a lot load-now left out with saved objects on it (native: too few scripts bound, or a partial load): a page-in would load them twice
        static void CslLoadNowLeft()
        {
            for (int i = 0; i < CloudedIc.Count(); i++)
            {
                ulong id = CloudedIc.Id(i);
                if (!CslDeferred(id)) continue;
                uint on = CloudedIc.Version() < 17 ? 0 : CloudedIc.DeferRow(Lo(id), Hi(id), 4);
                if (on != 0 && on != uint.MaxValue) SgNoScript(id, "load-now did not bind its scripts");
            }
        }

        // every deferred lot in now, through the live reader. True = some lots refused and the reader is held for them: they load whole at
        // their page-in, with their scripts, and a save waits for them; EA's body must not run (it disposes the reader).
        static bool CslLoadNow(int n, string cause)
        {
            List<ulong> ids = new List<ulong>();
            for (int i = 0; i < CloudedIc.Count(); i++) if (CslDeferred(CloudedIc.Id(i))) ids.Add(CloudedIc.Id(i));
            int fail = CloudedIc.DeferLoadNow();
            PatchCounters()[6076]++;
            string l = "cloudedsaveload: load-now lots " + n + " failed " + fail + " (" + cause + ")";
            ShortcutLog(l); DiagLine(l);
            foreach (ulong id in ids) try { if (!CslDeferred(id)) SgRowShort(id); } catch (Exception x) { SgThrew(id, "load-now ids", x); }
            int left = CslDeferCount();
            if (left <= 0) return false;
            try { CslLoadNowLeft(); } catch (Exception x) { SgThrew(0, "load-now left", x); }
            bool held = CslHold();
            DiagLine("cloudedsaveload: " + (held ? "" : "ERROR ") + "load-now left " + left + " deferred lots " + (held ? "with the reader held: they load at page-in" : "without a reader"));
            return held;
        }
        // ---- end of the rows without a reader ----

        static object[][] CslTables(object reader) { return reader == null ? null : (object[][])sCslTablesF.GetValue(reader); }

        static object CslAt(int index)
        {
            object[][] t = CslTables(sCslReader);
            return t == null || (index >> 8) >= t.Length ? null : t[index >> 8][index & 0xFF];
        }

        // EA's per-object post-load (PersistReader.ExecutePostLoads body: exceptions swallowed)
        static void CslPostLoad(object o, bool rename)
        {
            IPersistPostLoad p = o as IPersistPostLoad;
            if (p != null) try { p.PersistPostLoad(); } catch (Exception) { }
            IRenamePostLoad r = rename ? o as IRenamePostLoad : null;
            if (r != null) try { r.RenamePostLoad(); } catch (Exception) { }
        }

        static int CslBound(object o)
        {
            IScriptLogic s = o as IScriptLogic;
            if (s == null) return CloudedCore.kUnknown;
            try { return s.Proxy != null ? CloudedCore.kYes : CloudedCore.kNo; } catch (Exception) { return CloudedCore.kUnknown; }
        }

        // the hold at EndLoadObjects; false (nothing changed) when the reader is not there or not readable
        static bool CslHold()
        {
            if (!CslFields()) return false;
            object reader = sCslReaderF.GetValue(null);
            object[][] tables = CslTables(reader);
            if (tables == null) return false;
            sCslHeld.Clear();
            sCslIndex = new Dictionary<object, int>(new CslRefEq());
            sCslGi = new CslGroupIndex();
            int t0 = System.Environment.TickCount;
            int cmp = 0;
            for (int i = 0; i < tables.Length; i++)
                for (int j = 0; j < tables[i].Length; j++)
                {
                    object o = tables[i][j];
                    if (o != null && CloudedCore.HoldObject(o is IScriptLogic, CslBound(o)) && !sCslIndex.ContainsKey(o)) { sCslIndex[o] = (i << 8) | j; sCslHeld[(i << 8) | j] = false; }
                }
            if (sCslHeld.Count == 0) return false;
            for (int i = 0; i < tables.Length; i++)
                for (int j = 0; j < tables[i].Length; j++)
                {
                    IScriptObjectGroup g = tables[i][j] as IScriptObjectGroup;
                    if (g == null) continue;
                    int cmpG; bool bad; List<int> keys = CslAttachedHeld(g, out bad, out cmpG); cmp += cmpG;
                    if (bad || keys.Count > 0) { int gi = (i << 8) | j; sCslHeld[gi] = true; sCslGi.Add(gi, keys, bad); }
                }
            CslCost("hold", sCslIndex.Count, cmp, t0);
            bool rename = RenameAttribute.ShouldCallRenamePostLoad;
            for (int i = 0; i < tables.Length; i++)
                for (int j = 0; j < tables[i].Length; j++)
                    if (tables[i][j] != null && !sCslHeld.ContainsKey((i << 8) | j)) CslPostLoad(tables[i][j], rename);
            sCslReader = reader; sCslTasks = sCslTasksF.GetValue(null); sCslNative = sCslNativeF.GetValue(null);
            CslAlarmPark(tables);
            CslPark();
            PatchCounters()[6074]++;
            string l = "cloudedsaveload: hold lots " + CslDeferCount() + " objects " + sCslHeld.Count;
            ShortcutLog(l); DiagLine(l);
            return true;
        }

        // the attached objects of g that are held now (bad: the list threw)
        static List<int> CslAttachedHeld(IScriptObjectGroup g, out bool bad, out int cmp)
        {
            List<int> keys = new List<int>(); bad = false; cmp = 0;
            try
            {
                foreach (DictionaryEntry e in g.AttachedObjects)
                {
                    cmp++;
                    int k; bool grp;
                    if (e.Key != null && sCslIndex.TryGetValue(e.Key, out k) && sCslHeld.TryGetValue(k, out grp)) keys.Add(k);
                }
            }
            catch (Exception) { bad = true; }
            return keys;
        }

        // a group waits while any object it attaches is held and not yet post-loaded
        static bool CslGroupWaits(IScriptObjectGroup g)
        {
            try
            {
                foreach (DictionaryEntry e in g.AttachedObjects)
                {
                    int k; bool grp;
                    if (e.Key != null && sCslIndex.TryGetValue(e.Key, out k) && sCslHeld.TryGetValue(k, out grp)) return true;
                }
                return false;
            }
            catch (Exception) { return true; }   // unknown: waits for the last page-in
        }

        static void CslRestore() { if (sCslReader == null) return; sCslReaderF.SetValue(null, sCslReader); sCslTasksF.SetValue(null, sCslTasks); sCslNativeF.SetValue(null, sCslNative); }

        static void CslPark() { if (sCslReaderF == null) return; sCslReaderF.SetValue(null, null); sCslTasksF.SetValue(null, null); sCslNativeF.SetValue(null, null); }

        // after a deferred page-in (statics restored): the bound objects in save-index order, then the groups now ready
        static void CslAfterPageIn()
        {
            if (sCslReader == null) return;
            bool rename = RenameAttribute.ShouldCallRenamePostLoad;
            List<int> bound = new List<int>();
            int n = CloudedIc.Bound(-1);
            for (int i = 0; i < n; i++) { int k = CloudedIc.Bound(i); bool grp; if (sCslHeld.TryGetValue(k, out grp) && !grp) bound.Add(k); }
            bound.Sort();
            foreach (int k in bound) { sCslHeld.Remove(k); CslGi(k); CslPostLoad(CslAt(k), rename); PatchCounters()[6075]++; }
            if (bound.Count > 0) CslGroups(false, rename);
        }

        static void CslGroups(bool all, bool rename)
        {
            List<int> ready = new List<int>();
            int t0 = System.Environment.TickCount;
            int cmp = 0;
            if (all || sCslGi == null)
            {
                foreach (KeyValuePair<int, bool> kv in sCslHeld)
                    if (kv.Value) { IScriptObjectGroup g = CslAt(kv.Key) as IScriptObjectGroup; if (all || g == null || !CslGroupWaits(g)) ready.Add(kv.Key); }
            }
            else
            {
                // docs/389 S4: the groups whose last waiter was post-loaded, plus the few whose attached list was unreadable (old test)
                foreach (int k in sCslGi.TakeReady(delegate(int gk) { bool b; int c; IScriptObjectGroup gg = CslAt(gk) as IScriptObjectGroup; if (gg == null) return new List<int>(); List<int> h = CslAttachedHeld(gg, out b, out c); cmp += c; return b ? null : h; })) if (sCslHeld.ContainsKey(k)) ready.Add(k);
                foreach (int k in sCslGi.Unsure())
                {
                    cmp++;
                    if (!sCslHeld.ContainsKey(k)) { sCslGi.Forget(k); continue; }
                    IScriptObjectGroup g = CslAt(k) as IScriptObjectGroup;
                    if (g == null || !CslGroupWaits(g)) { sCslGi.Forget(k); ready.Add(k); }
                }
            }
            ready.Sort();
            foreach (int k in ready) { sCslHeld.Remove(k); CslGi(k); CslPostLoad(CslAt(k), rename); }
            CslCost(all ? "groups-all" : "groups", ready.Count, cmp, t0);
        }

        // docs/389 S4: an object left the held set (post-loaded): its groups lose one waiter
        static void CslGi(int k) { if (sCslGi != null) sCslGi.Resolve(k); }

        // docs/389 R2: light cost line, at most 200 per session
        static void CslCost(string step, int n, int cmp, int t0)
        {
            if (sCslCostLines >= 200) return;
            sCslCostLines++;
            try { CloudedIc.Log("clouded: cost saveload-" + step + " n=" + n + " cmp=" + cmp + " icalls=0 groups=" + (sCslGi == null ? 0 : sCslGi.Groups) + " ms=" + (System.Environment.TickCount - t0)); } catch (Exception) { }
        }

        // no deferred lot left: post-load what is still held (EA's order), dispose what EndLoadObjects would have disposed
        static void CslFinish()
        {
            if (sCslReader == null) return;
            CslRestore();
            try
            {
                bool rename = RenameAttribute.ShouldCallRenamePostLoad;
                List<int> objs = new List<int>();
                foreach (KeyValuePair<int, bool> kv in sCslHeld) if (!kv.Value) objs.Add(kv.Key);
                objs.Sort();
                foreach (int k in objs) { sCslHeld.Remove(k); CslGi(k); CslPostLoad(CslAt(k), rename); }
                CslGroups(true, rename);
                CslAlarmBackRaw(false, "leftovers");   // docs/418 §4.1: alarms of held objects on no deferred lot, at their saved time
                ShortcutLog("cloudedsaveload: finish leftovers " + objs.Count);
            }
            finally { CslDrop(); }
        }

        static void CslDrop()
        {
            if (sCslReader == null) return;
            CslPark();
            try { IDisposable d = sCslTasks as IDisposable; if (d != null) d.Dispose(); else if (sCslTasks != null) sCslTasks.GetType().GetMethod("Dispose", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null).Invoke(sCslTasks, null); } catch (Exception) { }
            try { ((IDisposable)sCslReader).Dispose(); } catch (Exception) { }
            sCslReader = sCslTasks = sCslNative = null; sCslHeld.Clear(); sCslIndex = null; sCslGi = null;
        }

        // CbPageIn around a deferred row
        static void CslBefore(bool deferred) { if (deferred) CslRestore(); }
        static void CslAfter(bool deferred)
        {
            if (!deferred || sCslReader == null) return;
            try { CslAfterPageIn(); } finally { CslPark(); }
        }
        static void CslAfterDone() { if (sCslReader != null && CslDeferCount() == 0) CslFinish(); }

        // ---- docs/418 §4.1: held objects' alarms and the catch-up T0 of a save-load deferred lot ----
        // A held object has no proxy; AlarmManager.Simulate drops a due timer whose callback target has none without calling it
        // (AlarmManager.cs:565-568), repeating ones too, so a plant's daily growth (set only in Plant.OnCreation, Plant.cs:2915) or
        // a dish's spoil step was lost for good once its time passed while deferred, and the replay counted from day 0. CslHold parks
        // every lot-manager timer whose callback target is a held non-Sim object kCslParkH later (EA's UpdateAlarmTime, memory only).
        // CbFinish puts the lot's back before its day replay and catch-up: catch-up on and in scope = CloudedCore.CslAlarmLeftH from
        // now (the replay fires every step from the save clock; nothing restored is overdue, so EA's one late fire adds no step);
        // else at the saved time (EA's late fire, once, no replay). No deferred lot: back at CslFinish; the save snapshot puts back
        // anything still parked first (never written parked). Household lots are never deferred; the model path skips the active
        // household's lot and an unknown scope; Sim targets are never parked.
        // AlarmManager.Global is parked too (2026-12-13: a running sprinkler's watering alarm is on it): back at its saved time as soon
        // as its object has a proxy, else at CslFinish. A callback on a component or helper of a held object counts as that object's.
        sealed class CslAl { public AlarmManager Mgr; public AlarmHandle Handle; public ulong Lot; public bool Deferred; public long Saved; public double PeriodH; public long T0; public bool Global; public GameObject Target; }
        static readonly List<CslAl> sCslAl = new List<CslAl>();
        static readonly Dictionary<ulong, long> sCslT0Of = new Dictionary<ulong, long>();
        static long sCslT0 = -1;   // the save clock at EndLoadObjects (DeferMatch proved it is the staged save's)
        const float kCslParkH = 438000f;   // 50 years; the same float back is EA's exact inverse

        static void CslT0Note(ulong id) { if (sCslT0 >= 0) sCslT0Of[id] = CslLotT0(id); }
        // docs/1001: a carried lot's T0 is its defer row's t0 (the clock its state froze at), else the save clock of this load
        static long CslLotT0(ulong id) { return CloudedCarryCore.LotT0(CslRowT0(id), sCslT0); }
        // the lot's defer-row t0 (0 = no carried row)
        static long CslRowT0(ulong id)
        {
            long row = 0;
            try { if (CslNative() && CloudedIc.Version() >= 14) { uint lo = CloudedIc.DeferRow(Lo(id), Hi(id), 2), hi = CloudedIc.DeferRow(Lo(id), Hi(id), 3); if (lo != uint.MaxValue && hi != uint.MaxValue) row = (long)(((ulong)hi << 32) | lo); } }
            catch (Exception) { }
            return row;
        }
        static long CslT0Peek(ulong id) { long t; return sCslT0Of.TryGetValue(id, out t) ? t : -1; }
        static long CslT0Take(ulong id) { long t = CslT0Peek(id); sCslT0Of.Remove(id); return t; }
        static void CslAlarmReset() { sCslAl.Clear(); sCslT0Of.Clear(); sCslAtOff.Clear(); sCslT0 = -1; }
        // model-restored alarms due at or before the save clock (alarm handle -> lot): the replay fires them at virtual 0 (CatchUpAlarm.AtOff)
        static readonly Dictionary<object, ulong> sCslAtOff = new Dictionary<object, ulong>();
        static bool CslAtOff(object handle) { return sCslAtOff.Count > 0 && sCslAtOff.ContainsKey(handle); }
        static void CslAtOffDrop(ulong id)
        {
            if (sCslAtOff.Count == 0) return;
            List<object> drop = new List<object>();
            foreach (KeyValuePair<object, ulong> kv in sCslAtOff) if (kv.Value == id) drop.Add(kv.Key);
            foreach (object k in drop) sCslAtOff.Remove(k);
        }

        // the held non-Sim object a callback acts on, or null (a helper that also holds a Sim or an interaction: not ours)
        static GameObject CslHeldTarget(Delegate cb)
        {
            object tg = cb == null ? null : cb.Target;
            if (tg == null || (!(tg is GameObject) && !(tg is ObjectComponent) && !(AcClosureType(tg.GetType()) && AcClosure(tg, new AcRec())))) return null;
            GameObject g;
            try { g = AcAnchor(tg); } catch (Exception) { return null; }
            return g == null || g is Sim || !sCslIndex.ContainsKey(g) ? null : g;
        }

        // the manager that holds a parked alarm now: Global may have been replaced since the hold
        static AlarmManager CslAlMgr(CslAl a)
        {
            AlarmManager g = AlarmManager.Global;
            if (!a.Global || g == null || ReferenceEquals(g, a.Mgr)) return a.Mgr;
            IDictionary timers = sCxTimers.GetValue(g) as IDictionary;
            IList ts = timers != null && timers.Contains(a.Handle) ? timers[a.Handle] as IList : null;
            if (ts == null || ts.Count == 0) return a.Mgr;
            Delegate cb = sCxCb.GetValue(ts[0]) as Delegate;
            return cb != null && ReferenceEquals(AcAnchor(cb.Target), a.Target) ? g : a.Mgr;
        }

        static void CslAlarmPark(object[][] tables)
        {
            CslAlarmReset();
            sCslT0 = SimClock.CurrentTicks;
            if (!CxReflect()) { ShortcutLog("cloudedsaveload: alarms park reflect-failed"); return; }
            long tph = SimClock.ConvertToTicks(1f, TimeUnit.Hours);
            Dictionary<object, bool> mgrs = new Dictionary<object, bool>(new CslRefEq());
            List<Lot> lots = new List<Lot>();
            try { foreach (Lot l in LotManager.AllLots) if (l != null) lots.Add(l); } catch (Exception) { }
            for (int i = 0; i < tables.Length; i++) for (int j = 0; j < tables[i].Length; j++) { Lot l = tables[i][j] as Lot; if (l != null) lots.Add(l); }
            lots.Add(null);   // AlarmManager.Global itself, when it is no loaded lot's
            int globals = 0;
            foreach (Lot l in lots)
            {
                AlarmManager m; bool world = false;
                try { m = l == null ? AlarmManager.Global : l.AlarmManager; } catch (Exception) { continue; }
                try { world = l != null && l.IsWorldLot; } catch (Exception) { }
                if (m == null || mgrs.ContainsKey(m)) continue;
                bool global = CloudedAlarmCarryCore.ParkGlobal(ReferenceEquals(m, AlarmManager.Global), world);
                ulong lid = global ? 0 : l.LotId;
                mgrs[m] = true;
                IDictionary timers = sCxTimers.GetValue(m) as IDictionary;
                if (timers == null) continue;
                List<CslAl> found = new List<CslAl>();
                foreach (DictionaryEntry e in timers)
                {
                    IList ts = e.Value as IList;
                    if (ts == null || ts.Count == 0 || (bool)sCxCleared.GetValue(ts[0], null)) continue;
                    Delegate cb = sCxCb.GetValue(ts[0]) as Delegate;
                    GameObject tg = CslHeldTarget(cb);
                    if (tg == null) continue;
                    CslAl a = new CslAl(); a.Mgr = m; a.Handle = (AlarmHandle)e.Key; a.Global = global; a.Target = tg;
                    a.Lot = lid; a.Deferred = !global && CslDeferred(lid); a.T0 = global ? sCslT0 : CslLotT0(lid);
                    a.Saved = ((DateAndTime)sCxTicks.GetValue(ts[0])).Ticks;
                    a.PeriodH = (bool)sCxRepeating.GetValue(ts[0], null) ? (double)SimClock.ConvertToTicks((float)sCxRepLen.GetValue(ts[0]), (TimeUnit)sCxUnit.GetValue(ts[0], null)) / tph : 0;
                    found.Add(a);
                }
                foreach (CslAl a in found) { m.UpdateAlarmTime(a.Handle, kCslParkH, TimeUnit.Hours); sCslAl.Add(a); if (global) globals++; }
            }
            string ln = "cloudedsaveload: alarms parked " + sCslAl.Count + " managers " + mgrs.Count + " global " + globals;
            ShortcutLog(ln); DiagLine(ln);
        }

        // CbFinish: the lot's parked alarms back (model = its catch-up replays them from the save clock)
        static void CslAlarmBack(ulong id, Lot lot, bool model)
        {
            if (sCslAl.Count == 0) return;
            if (model && (lot == null || Household.ActiveHousehold == null || lot.Household == Household.ActiveHousehold)) model = false;   // unknown scope / household: EA's late fire, no replay
            int g = CslAlarmBackIf(delegate(CslAl a) { return CslBackHow(a, id) == CloudedAlarmCarryCore.kBackSaved; }, false);
            if (g > 0) CbDiag("cloudedsaveload: global alarms back lot=0x" + id.ToString("X16") + " n=" + g);
            int n = CslAlarmBackIf(delegate(CslAl a) { return CslBackHow(a, id) == CloudedAlarmCarryCore.kBackReplay; }, model);
            if (n > 0) CbDiag("cloudedsaveload: alarms back lot=0x" + id.ToString("X16") + " n=" + n + " model=" + (model ? "yes" : "no"));
        }

        static int CslBackHow(CslAl a, ulong id) { return CloudedAlarmCarryCore.ParkedBack(a.Global, a.Lot == id, a.Global && CslBound(a.Target) == CloudedCore.kYes); }

        // all = the save snapshot (nothing written parked); else the leftovers of no deferred lot (CslFinish); both at the saved time
        static void CslAlarmBackRaw(bool all, string why)
        {
            if (sCslAl.Count == 0) return;
            List<CslAl> got = all ? new List<CslAl>() : null;
            int n = CslAlarmBackIf(delegate(CslAl a) { return all || !a.Deferred; }, false, got);
            if (got != null) sCslSaveBack = got;   // CslAlarmRepark puts these back after the write
            if (n > 0) { string l = "cloudedsaveload: alarms back " + why + " n=" + n + " model=no"; ShortcutLog(l); DiagLine(l); }
        }

        // the save snapshot's restored alarms, parked again once the write is done (SaveBarrier finally): EA deletes a still-parked
        // alarm of a held object without a proxy, so the memory state after the save must equal the one before it
        static List<CslAl> sCslSaveBack;
        static void CslAlarmRepark()
        {
            List<CslAl> got = sCslSaveBack; sCslSaveBack = null;
            if (got == null || got.Count == 0) return;
            int n = 0;
            foreach (CslAl a in got)
            {
                try { a.Mgr.UpdateAlarmTime(a.Handle, kCslParkH, TimeUnit.Hours); sCslAl.Add(a); n++; } catch (Exception) { }
            }
            if (n > 0) { string l = "cloudedsaveload: alarms re-parked after save n=" + n; ShortcutLog(l); DiagLine(l); }
        }

        static int CslAlarmBackIf(Predicate<CslAl> pick, bool model, List<CslAl> into = null)
        {
            long tph = SimClock.ConvertToTicks(1f, TimeUnit.Hours), now = SimClock.CurrentTicks;
            int n = 0;
            for (int i = sCslAl.Count - 1; i >= 0; i--)
            {
                CslAl a = sCslAl[i];
                if (!pick(a)) continue;
                sCslAl.RemoveAt(i);
                if (into != null) into.Add(a);
                try
                {
                    a.Mgr = CslAlMgr(a);
                    a.Mgr.UpdateAlarmTime(a.Handle, -kCslParkH, TimeUnit.Hours);   // its saved time (a removed handle: EA's no-op)
                    double dtH = (double)(now - a.T0) / tph;   // docs/1001: per lot (a carried lot counts from its own T0)
                    if (model && dtH > 0)
                    {
                        double vH = (double)(a.Saved - a.T0) / tph;
                        double want = now + CloudedCore.CslAlarmLeftH(vH, a.PeriodH, dtH) * tph;
                        if (CloudedCore.CslDueAtT0(vH, a.PeriodH)) sCslAtOff[a.Handle] = a.Lot;
                        a.Mgr.UpdateAlarmTime(a.Handle, (float)((want - a.Saved) / tph), TimeUnit.Hours);
                    }
                    n++;
                }
                catch (Exception) { }
            }
            return n;
        }

        // save barrier settle pass (docs/412 §3.2.2b): no lot stays deferred into a save (the save writes from memory, as EA's); the
        // barrier repeats the pass and logs what is left at its cap (counter 6077). Returns the lots paged in this pass.
        // The retry (docs/370 §10.2, Rodney 12-11) is SgRetry, for every lot that is out; the refusal is CslSaveRefuse, run by the barrier's write.
        static int CslPageInDeferred(string why)
        {
            HsBeforeSave();   // docs/394 §15: boats under way snap to their port first (CloudedHbSail.cs)
            if (!CslNative()) return 0;
            CslArm();
            int left = CslDeferCount();
            if (left <= 0) return 0;
            List<ulong> ids = new List<ulong>();
            for (int i = 0; i < CloudedIc.Count(); i++) { ulong id = CloudedIc.Id(i); if (CslDeferred(id)) ids.Add(id); }
            foreach (ulong id in ids)
            {
                try { if (CarryPick(id, why.StartsWith("travel"))) continue; } catch (Exception x) { ShortcutLog("clouded carry: pick threw " + x.GetType().Name); }   // docs/1001: carried lots stay out
                try { CbPageIn(id, "before " + why); } catch (Exception x) { ShortcutLog("cloudedsaveload: before " + why + " threw " + x.GetType().Name); }
            }
            return Math.Max(0, left - CslDeferCount());   // what is still out: SgRetry (CloudedSaveGuard.cs), the pass's last step
        }

        // the script-less count the ensure gate compares at this lot's page-in, by the gate's own rule; a held lot stays unknown
        // a lot whose check still waits (a save that did not settle) is not judged: a lost script would be counted as normal, so its
        // row keeps the base the check judges against, else stays unknown
        static void CslStageEnsure(ulong id)
        {
            try
            {
                int n, ns = 0;
                string via;
                if (sCbChecks.Exists(c => c.Id == id)) { ns = CbEnsureBase(id, out via); if (ns < 0) return; }
                else if (sCbEnsureHeld.ContainsKey(id)) return;
                else foreach (ulong o in CbLotIds(id, out n)) if (CbEnsureNoScript(o)) ns++;
                CloudedIc.DeferStage(6, Lo(id), Hi(id), CloudedCore.EnsurePack(0u, ns), 0, 0);
            }
            catch (Exception x) { ShortcutLog("cloudedsaveload: script-less count lot 0x" + id.ToString("X16") + " threw " + x.GetType().Name + " (unknown)"); }
        }

        static void CslStage()
        {
            long stageT0 = CbNowUs();   // docs/1056 step 1 (SV-S8): ms= appended to the mark line
            CbClock();   // the list carries the game guid and the clock of this save
            Lot first = null;
            foreach (Lot l in LotManager.AllLots) if (l != null && !l.IsWorldLot) { first = l; break; }
            int src = first == null ? -9 : CloudedIc.DeferStage(0, Lo(first.LotId), Hi(first.LotId), 0, 0, 0);
            if (src != 0)
            {   // docs/370 §10.3: a refused source used to return silently (EA laptop 12-09: save-loaded MemoryDB lots, no mark line at all)
                string r = "cloudedsaveload: mark refused source rc " + src + (first == null ? " (no lot)" : " lot 0x" + first.LotId.ToString("X16")) + " (no list staged; the next load loads every lot)";
                ShortcutLog(r); DiagLine(r);
                return;
            }
            Household hh = Household.ActiveHousehold;
            Lot active = LotManager.ActiveLot;
            Vector3 cam = CameraController.GetTarget();
            Sim[] sims = Sims3.Gameplay.Queries.GetObjects<Sim>();
            bool refsKnown, scriptKnown;
            Dictionary<ulong, bool> refs = CldSimRefs(sims, out refsKnown), scriptRefs = CldScriptRefs(out scriptKnown);
            bool future = GameUtils.IsFutureWorld(), vacantOn = CbVacantOn();
            Dictionary<ulong, bool> sp = CbSpawned();   // as the mark: without the random fruit and spawns (docs/370 §104 R2)
            int added = 0, vacant = 0, empty = 0, other = 0, reclouded = 0, npcHomes = 0, warpKept = 0, noScript = 0;
            bool npcOn = ShortcutOn("cloudedsaveloadnpc") && UdOn(), gate = npcOn && UhOn();   // docs/370 §10.2 NPC homes (docs/410 S6)
            int[] why = new int[64];
            // householdtargets: a lot the household reaches (wish, opportunity, job target) loads whole at the next load: EA drops a wish
            // or opportunity whose object is missing. No household or an incomplete walk = unknown: no new lot is listed.
            bool hwOn = ShortcutOn("householdtargets"), hwKnown = false; int hwKept = 0;
            Dictionary<object, bool> hwLots = null;
            sOppWalkKeep = true;   // clouddesimopp's walk exception would drop a lot from the save's load list
            if (hwOn && hh != null) try { hwLots = RcHouseLots(hh, out hwKnown); } catch (Exception) { hwKnown = false; }
            sOppWalkKeep = false;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                try
                {
                    if (CarryStage(lot.LotId)) { added++; continue; }   // docs/1001: a carried lot keeps its load row and T0
                    if (sSgNoScript.ContainsKey(lot.LotId)) { noScript++; continue; }   // this save holds it without its saved scripts: not listed, the next load loads it as EA does
                    CloudedCore.LotFacts f = new CloudedCore.LotFacts();
                    CldFacts(f, lot, hh, active, cam, sims, refs, refsKnown, future);
                    CldScriptFact(f, lot, scriptRefs, scriptKnown);
                    int community = lot.IsCommunityLot ? CloudedCore.kYes : CloudedCore.kNo;
                    int owned = lot.Household != null || f.PurchasableVenue != CloudedCore.kNo ? CloudedCore.kYes : CloudedCore.kNo;
                    bool vac = CloudedCore.VacantRow(f, vacantOn) && f.Occupied == CloudedCore.kNo;   // vacant home (NPC homes only below, with the far-first gate open)
                    // docs/370 §10.2 + docs/410 S6: an NPC home with no Sim on it or referring to it; its residents with no Sim are held
                    // far at load (UdReinstate -> UhHoldAtLoad). Only the residential / occupied rules are lifted (DesimClear).
                    bool npc = UnloadDesimCore.NpcHomeLift(npcOn, gate, f);
                    if (npc) f.DesimClear = CloudedCore.kYes;
                    int d = CloudedCore.Decide(f, vacantOn);
                    npc = npc && d == CloudedCore.kCloudable;
                    if (!npc && !CloudedCore.DeferListable(d, community, owned, vac)) { if (d >= 0 && d < why.Length) why[d]++; else other++; continue; }
                    if (CloudedCore.HouseholdTargetKeep(hwOn, hwKnown, hwKnown && hwLots.ContainsKey(lot))) { hwKept++; continue; }
                    // docs/370 §208: a lot re-clouded this session (out now, or paged in for this save) loads whole at the next load: its
                    // deferred page-in read 0 objects from the save (EA 1208w China, bound 0 of 0, rc=-21 forever)
                    if (sRcLots.ContainsKey(lot.LotId) || sRcSaved.ContainsKey(lot.LotId)) { reclouded++; continue; }
                    if (CbWarpRefusal(lot, true) != null) { warpKept++; continue; }   // docs/370 §234: Decide saw no object hold (they are the mark's)
                    CbLotState st = CbStateMk(lot, lot.LotId, sp, "stage");
                    if (st.Count <= 0) { empty++; continue; }
                    if (CloudedIc.DeferStage(vac || npc ? 4 : 1, Lo(lot.LotId), Hi(lot.LotId), (uint)st.Count, st.Census, st.Worth) > 0) { CslStageEnsure(lot.LotId); added++; if (vac) vacant++; if (npc) { npcHomes++; PatchCounters()[kUhNpcListed]++; } FpMark(lot, lot.LotId, sp); }   // op 4: residential row (native CL_VACANT), as born NPC homes   // docs/370 §145: the save-load lot's identity basis (kCloudedBornIdentity; nothing when off)
                }
                catch (Exception x) { ShortcutLog("cloudedsaveload: stage lot 0x" + lot.LotId.ToString("X16") + " threw " + x.GetType().Name + " (not listed)"); }
            }
            string mix = "";
            for (int i = 0; i < why.Length; i++) if (why[i] > 0) mix += (mix.Length > 0 ? ", " : "") + (i == CloudedCore.kCloudable ? "not community / vacant / owned" : CloudedCore.Name(i)) + " " + why[i];
            if (hwKept > 0) mix += (mix.Length > 0 ? ", " : "") + "household target " + hwKept + (hwKnown ? "" : " (unknown)");
            if (warpKept > 0) mix += (mix.Length > 0 ? ", " : "") + "named warp " + warpKept;
            if (noScript > 0) mix += (mix.Length > 0 ? ", " : "") + "without saved scripts " + noScript;
            if (empty > 0) mix += (mix.Length > 0 ? ", " : "") + "no objects " + empty;
            if (reclouded > 0) mix += (mix.Length > 0 ? ", " : "") + "re-clouded " + reclouded;
            if (other > 0) mix += (mix.Length > 0 ? ", " : "") + "other " + other;
            string ln = "cloudedsaveload: mark source=save lots=" + added + " vacant=" + vacant + " refused " + (mix.Length > 0 ? mix : "none") + "; npc-homes=" + npcHomes + (npcOn && !gate ? " (far gate closed)" : "") + CostLinesCore.MsTail(CbNowUs() - stageT0);   // docs/1056 step 1: ms= last; docs/410 S6: appended, so the lots / vacant / refused regexes keep matching
            ShortcutLog(ln); DiagLine(ln);
            FpMarkSum();   // docs/370 §145: the identity capture price, stage included
        }

        // harness: the vanilla reference (a load of the save with clouded off): object count + class census of every lot
        static string CslCensusDump()
        {
            if (!CslNative()) return "cloudedborn: censusdump unavailable (ts3native without the save-load calls)";
            Dictionary<ulong, bool> sp = CbSpawned();
            CloudedIc.Census(0, 0, 0, 0, 0);
            int n = 0;
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                CbLotState st = CbStateMk(lot, lot.LotId, sp, "censusdump");   // as the stage and the page-in check count it
                if (CloudedIc.Census(1, Lo(lot.LotId), Hi(lot.LotId), (uint)Math.Max(st.Count, 0), st.Census) != uint.MaxValue) n++;
            }
            uint w = CloudedIc.Census(2, 0, 0, 0, 0);
            string r = "cloudedborn: censusdump lots " + n + (w == uint.MaxValue ? " write FAILED" : " written");
            DiagLine(r);
            return r;
        }

        // harness gate (docs/370 §10.2 NPC homes, docs/410 S6): the household data of every NPC home (members, funds, family and fridge
        // inventory) is equal after a save made while the home was deferred and a load of it. "mark"
        // keeps the digest in memory (the harness reloads in the same process), "check" compares. Read only; household homes are skipped.
        static Dictionary<ulong, string> sCslNpcDigest;
        static string CslNpcDigest(string mode)
        {
            Household act = Household.ActiveHousehold;
            Dictionary<ulong, string> now = new Dictionary<ulong, string>();
            foreach (Household h in new List<Household>(Household.sHouseholdList))
            {
                if (h == null || h == act || h.LotHome == null || h.LotHome.IsWorldLot) continue;
                List<string> m = new List<string>();
                foreach (SimDescription d in h.AllSimDescriptions)
                    m.Add(d.SimDescriptionId.ToString("X16"));   // a member's own inventory rides on its Sim (held far or de-simmed after the load): not compared
                m.Sort(StringComparer.Ordinal);
                string fam = h.SharedFamilyInventory == null || h.SharedFamilyInventory.Inventory == null ? "-" : h.SharedFamilyInventory.Inventory.NumItemsStored + "/" + h.SharedFamilyInventory.Inventory.Worth();
                string fr = h.SharedFridgeInventory == null || h.SharedFridgeInventory.Inventory == null ? "-" : h.SharedFridgeInventory.Inventory.NumItemsStored.ToString();
                now[h.HouseholdId] = "lot 0x" + h.LotHome.LotId.ToString("X16") + " funds " + h.FamilyFunds + " fam " + fam + " fridge " + fr + " sims " + string.Join(",", m.ToArray());
            }
            if (mode == "mark") { sCslNpcDigest = now; string mk = "cloudedsaveload: npc-digest marked homes " + now.Count; DiagLine(mk); return mk; }   // logged too: the queue count-regex reads the log, not the step reply
            if (sCslNpcDigest == null) return "cloudedsaveload: npc-digest check no mark";
            int equal = 0; List<string> diff = new List<string>();
            foreach (KeyValuePair<ulong, string> kv in sCslNpcDigest)
            {
                string got;
                if (now.TryGetValue(kv.Key, out got) && got == kv.Value) equal++;
                else diff.Add("hh 0x" + kv.Key.ToString("X16") + " was {" + kv.Value + "} now {" + (got ?? "gone") + "}");
            }
            string r = "cloudedsaveload: npc-digest homes " + sCslNpcDigest.Count + " equal " + equal + " differs " + diff.Count;
            if (diff.Count > 0) r += " [" + string.Join("; ", diff.ToArray()) + "]";
            DiagLine(r);
            return r;
        }

        // harness gate: every lot on this load's defer list holds the vanilla census (count + class census) once paged in
        static string CslRoundTrip()
        {
            if (!CslNative()) return "cloudedborn: saveload-roundtrip unavailable (ts3native without the save-load calls)";
            Dictionary<ulong, bool> sp = CbSpawned();
            int listed = 0, equal = 0, pending = 0;
            List<string> diff = new List<string>();
            foreach (Lot lot in LotManager.AllLots)
            {
                if (lot == null || lot.IsWorldLot) continue;
                uint lo = Lo(lot.LotId), hi = Hi(lot.LotId);
                if (CloudedIc.DeferRow(lo, hi, 0) == uint.MaxValue) continue;
                listed++;
                int k = CbIndex(lot.LotId);
                if (k >= 0 && CslDeferred(lot.LotId)) { pending++; continue; }
                uint wantN = CloudedIc.Census(3, lo, hi, 0, 0), wantC = CloudedIc.Census(3, lo, hi, 1, 0);
                CbLotState st = CbStateMk(lot, lot.LotId, sp, "roundtrip");
                int now = st.Count;
                uint census = st.Census;
                if (wantN != uint.MaxValue && now == (int)wantN && census == wantC) equal++;
                else diff.Add("0x" + lot.LotId.ToString("X16") + " objects " + now + "/" + (wantN == uint.MaxValue ? "none" : wantN.ToString()) + " census " + census.ToString("x8") + "/" + wantC.ToString("x8"));
            }
            string r = "cloudedborn: saveload-roundtrip listed " + listed + " equal " + equal + " differs " + diff.Count + " pending " + pending;
            if (diff.Count > 0) r += " [" + string.Join("; ", diff.ToArray()) + "]";
            DiagLine(r);
            return r;
        }

        // harness gate (docs/370 §10.3): one deferred lot pages in on demand (not through a save) and equals the vanilla census
        // of the save it was deferred from; the household lots are never picked (they are never deferred)
        // harness (docs/418 §4.1, op saveload-parked): our parked list and every lot-manager timer due over kCslFarH sim hours from
        // now (a parked alarm sits 438000 h out; EA sets none that far). After a save, and on a load with cloudedsaveload off, both 0.
        const double kCslFarH = 100000;
        static string CslParkedCheck()
        {
            int far = 0, timers = 0, mgrN = 0;
            if (!CxReflect()) return "cloudedsaveload: parked " + sCslAl.Count + " far reflect-failed";
            long now = SimClock.CurrentTicks, lim = now + (long)(kCslFarH * SimClock.ConvertToTicks(1f, TimeUnit.Hours));
            Dictionary<object, bool> mgrs = new Dictionary<object, bool>(new CslRefEq());
            int globalFar = 0;
            IDictionary gts = AlarmManager.Global == null ? null : sCxTimers.GetValue(AlarmManager.Global) as IDictionary;
            if (gts != null) foreach (DictionaryEntry e in gts) { IList tl = e.Value as IList; if (tl != null && tl.Count > 0 && ((DateAndTime)sCxTicks.GetValue(tl[0])).Ticks > lim) globalFar++; }
            foreach (Lot l in LotManager.AllLots)
            {
                AlarmManager m;
                try { m = l == null ? null : l.AlarmManager; } catch (Exception) { continue; }
                if (m == null || ReferenceEquals(m, AlarmManager.Global) || mgrs.ContainsKey(m)) continue;
                mgrs[m] = true; mgrN++;
                IDictionary ts = sCxTimers.GetValue(m) as IDictionary;
                if (ts == null) continue;
                foreach (DictionaryEntry e in ts)
                {
                    IList tl = e.Value as IList;
                    if (tl == null || tl.Count == 0) continue;
                    timers++;
                    if (((DateAndTime)sCxTicks.GetValue(tl[0])).Ticks > lim) far++;
                }
            }
            string r = "cloudedsaveload: parked " + sCslAl.Count + " far " + far + " timers " + timers + " managers " + mgrN + " global-far " + globalFar;
            DiagLine(r);
            return r;
        }

        // byAlarms (docs/418 §4.1, op saveload-pageone:alarms): the deferred lot with the most parked object alarms, so the
        // catch-up has plants / food to replay; clouded-catchup: state then reads that lot (sCxPick)
        static string CslPageOne(bool byAlarms)
        {
            if (!CslNative()) return "cloudedsaveload: pageone unavailable (ts3native without the save-load calls)";
            ulong id = 0;
            int parked = 0;
            if (byAlarms)
            {
                Dictionary<ulong, int> per = new Dictionary<ulong, int>();
                foreach (CslAl a in sCslAl) if (a.Deferred && CslDeferred(a.Lot)) { int c; per.TryGetValue(a.Lot, out c); per[a.Lot] = c + 1; }
                foreach (KeyValuePair<ulong, int> kv in per) if (kv.Value > parked) { parked = kv.Value; id = kv.Key; }
            }
            for (int i = 0; i < CloudedIc.Count() && id == 0; i++) if (CslDeferred(CloudedIc.Id(i))) id = CloudedIc.Id(i);
            if (id == 0) return "cloudedsaveload: pageone none deferred";
            sCxPick = id;
            // The page-in is only started here. The objects get their script init in the host's next simulate pass, so a census taken
            // in this call differed from the save's (1212e smoke, sv-core-saveload: "equal no objects 2/2"). CbFinish judges the lot;
            // CslPageOneJudge compares there and saveload-pageone-result answers once it has.
            sCslPageOne = id; sCslPageOneLine = null; sCslPageOneParked = byAlarms ? parked : -1; sCslPageOneN = uint.MaxValue; sCslPageOneC = 0;
            bool ok = CbPageIn(id, "harness saveload-pageone");
            Lot lot = LotManager.GetLot(id);
            if (!ok || lot == null || CslDeferred(id)) { sCslPageOne = 0; return "cloudedsaveload: pageone lot=0x" + id.ToString("X16") + " in no"; }
            uint lo = Lo(id), hi = Hi(id);
            if (sCslPageOneLine == null) { sCslPageOneN = CloudedIc.Census(3, lo, hi, 0, 0); sCslPageOneC = CloudedIc.Census(3, lo, hi, 1, 0); }   // the save's census as of the start, used if the row is gone at the check
            string r = "cloudedsaveload: pageone lot=0x" + id.ToString("X16") + " started" + (byAlarms ? " parked " + parked : "");
            DiagLine(r);
            return r;
        }

        static ulong sCslPageOne; static string sCslPageOneLine; static int sCslPageOneParked = -1; static uint sCslPageOneN, sCslPageOneC;
        static void CslPageOneReset() { sCslPageOne = 0; sCslPageOneLine = null; sCslPageOneParked = -1; }

        // CbFinish, right after it judged the lot (before the catch-up changes it): the harness lot against the census of the save
        static void CslPageOneJudge(Lot lot, ulong id, bool judged)
        {
            if (id != sCslPageOne || sCslPageOneLine != null) return;
            string head = "cloudedsaveload: pageone lot=0x" + id.ToString("X16");
            if (lot == null || CslDeferred(id)) { sCslPageOneLine = head + " in no"; DiagLine(sCslPageOneLine); return; }
            uint lo = Lo(id), hi = Hi(id), wantN = CloudedIc.Census(3, lo, hi, 0, 0), wantC = CloudedIc.Census(3, lo, hi, 1, 0);   // the census of the save the lot was deferred from
            if (wantN == uint.MaxValue) { wantN = sCslPageOneN; wantC = sCslPageOneC; }
            CbLotState st = CbStateMk(lot, id, CbSpawned(), "pageone");
            bool eq = wantN != uint.MaxValue && st.Count == (int)wantN && st.Census == wantC;
            sCslPageOneLine = head + " in yes equal " + (eq ? "yes" : "no") + " objects " + st.Count + "/" +
                       (wantN == uint.MaxValue ? "none" : wantN.ToString()) + " census " + st.Census.ToString("x8") + "/" + wantC.ToString("x8") + " check " + (judged ? "ok" : "failed")
                       + (sCslPageOneParked >= 0 ? " parked " + sCslPageOneParked : "");
            DiagLine(sCslPageOneLine);
        }

        // op saveload-pageone-result: the judged line, "pending" until CbFinish ran (the repro polls it and fails when it never does)
        static string CslPageOneResult()
        {
            if (sCslPageOne == 0) return "cloudedsaveload: pageone none started";
            return sCslPageOneLine ?? "cloudedsaveload: pageone lot=0x" + sCslPageOne.ToString("X16") + " pending";
        }

        // harness gate (household untouched): no deferred row is the active household's home, a lot it owns, the active lot, or a
        // lot a household Sim stands on; with no active household the answer is "unknown" (counts as household: the gate fails)
        static string CslHouseholdCheck()
        {
            if (!CslNative()) return "cloudedsaveload: household check unavailable";
            Household hh = Household.ActiveHousehold;
            if (hh == null) return "cloudedsaveload: household check unknown (no active household)";
            Dictionary<ulong, bool> hhLots = new Dictionary<ulong, bool>();
            if (hh.LotHome != null) hhLots[hh.LotHome.LotId] = true;
            if (LotManager.ActiveLot != null) hhLots[LotManager.ActiveLot.LotId] = true;
            foreach (Sim s in hh.AllActors) if (s != null && s.LotCurrent != null) hhLots[s.LotCurrent.LotId] = true;
            int deferred = 0, bad = 0;
            string named = "";
            for (int i = 0; i < CloudedIc.Count(); i++)
            {
                ulong id = CloudedIc.Id(i);
                if (!CslDeferred(id)) continue;
                deferred++;
                if (hhLots.ContainsKey(id) || HhDeedHolds(hh, id)) { bad++; named += " 0x" + id.ToString("X16"); }
            }
            string r = "cloudedsaveload: household deferred " + bad + " of " + deferred + " (household lots " + hhLots.Count + ")" + named;
            DiagLine(r);
            return r;
        }

        public class CslHooks
        {
            static void EndLoadHook()
            {
                // a hold exists: its deferred lots bind against the stashed reader; a second load-now fails every one (1212c smoke: 10 of 10)
                if (sCslReader != null) { DiagLine("cloudedsaveload: end-load with a hold, deferred " + CslDeferCount() + " kept"); EndLoadOrig(); return; }
                int n = CslDeferCount();
                if (n > 0)
                {
                    try
                    {
                        bool match = false;
                        if (ShortcutOn("cloudedsaveload") && ShortcutOn("cloudedborn"))
                        {
                            ulong g = LoadSaveManager.GetCurrentGameGuid(); long t = SimClock.CurrentTicks;
                            match = CloudedIc.DeferMatch(Lo(g), Hi(g), Lo((ulong)t), Hi((ulong)t)) != 0;
                        }
                        if (match && CslHold()) return;   // EA's statics are stashed: its body would find nothing to do
                        if (CslLoadNow(n, match ? "hold refused" : "list for another game or clock, or switch off")) return;
                    }
                    catch (Exception x)
                    {
                        ShortcutLog("cloudedsaveload: end-load threw " + x.GetType().Name + ": " + x.Message);
                        if (sCslReader != null) return;   // held and stashed: the page-ins bind it
                        try { if (CslLoadNow(n, "end-load threw")) return; } catch (Exception) { if (sCslReader != null) return; }   // not held: vanilla load
                    }
                }
                EndLoadOrig();
            }
            static void EndLoadOrig() { } // receives ScriptCore.LoadSaveManager.EndLoadObjects' original body
        }

        // the save barrier's write (CloudedSaveBarrier.cs SbRun) asks this first, after the settle and its retry (merge 1212: the
        // lane's refusal, docs/370 §10.2, carried into the barrier). True = refuse a normal save while any deferred lot is still out
        // (-1 = unknown counts as out): EA keeps the old file, once per lot, then written after a full copy (Rodney 2026-12-24, SgOutRefuse). A travel save is written as is.
        static string SgLotNames(List<ulong> ids)
        {
            List<string> n = new List<string>();
            foreach (ulong id in ids)
            {
                if (n.Count == 5) { n.Add("more"); break; }
                Lot lot = id == 0 ? null : LotManager.GetLot(id);
                string s = lot == null ? null : string.IsNullOrEmpty(lot.Name) ? lot.Address : lot.Name;
                n.Add(string.IsNullOrEmpty(s) ? "lot 0x" + id.ToString("X16") : s);
            }
            return n.Count == 0 ? "(unknown)" : string.Join(", ", n.ToArray());
        }

        static bool CslSaveRefuse(bool travel, string why, bool counted)
        {
            int left;
            List<ulong> ids;
            ids = SgOutChecked(); left = ids.Count;   // a throw refuses once (CloudedSaveGuard.cs)
            bool ignored = CloudedSaveGuardCore.Written(travel, why);   // a refusal would lose everything since the last save, not one lot
            bool refuse = SgOutRefuse(ids, ignored, why);
            if (CloudedSaveGuardCore.GoneTold(ignored, refuse) && ids != null && ids.Exists(o => !sSgNoScript.ContainsKey(o))) SgNotice(CloudedSaveGuardCore.kGoneLots);
            if (ids != null) left = ids.Count;   // with the lots that are in without their scripts
            if (refuse && CloudedSaveGuardCore.Told(why) && ids != null)
            {   // lots that are out only: a lot without its scripts is judged by SgNoScriptRefuse
                List<ulong> outOnly = ids.FindAll(o => !sSgNoScript.ContainsKey(o));
                if (outOnly.Count > 0) SgNotice(CloudedSaveGuardCore.ForKind(why, CloudedSaveGuardCore.Separate ? CloudedSaveGuardCore.SepOutNotice(SgLotNames(outOnly)) : CloudedSaveGuardCore.OutNotice(SgLotNames(outOnly))));
            }
            if (left != 0)
            {
                if (!counted) PatchCounters()[6077]++;
                if (ignored) PatchCounters()[9334]++;
                string lots = "";
                if (ids != null) foreach (ulong id in ids) { if (lots.Length > 900) { lots += " ..."; break; } lots += " 0x" + id.ToString("X16") + " (" + SgOutReason(id) + ")"; }
                string l = "cloudedsaveload: ERROR " + left + " deferred lots did not page in before the " + why
                    + (ignored ? " (travel, town move or the target is gone; written as their page, which we keep with the manifest)" : " (written as they are, after a full copy of the save where one is possible)") + " lots" + (lots.Length > 0 ? lots : " ?");
                ShortcutLog(l); DiagLine(l);
            }
            return refuse;
        }

        // harness (docs/370 §212): every live object of one class name, its lot and spot; tells a lost object from one saved on
        // another lot. Read-only.
        static string CslFindClass(string name)
        {
            string r = "cloudedborn: findclass " + name;
            int n = 0;
            foreach (Sims3.Gameplay.Abstracts.GameObject g in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Abstracts.GameObject>())
            {
                if (g == null || g.HasBeenDestroyed || g.GetType().Name != name) continue;
                n++;
                if (n > 16) continue;
                Lot l = g.LotCurrent; Vector3 p = g.Position;
                r += " [0x" + g.ObjectId.Value.ToString("X16") + " lot=" + (l == null ? "none" : "0x" + l.LotId.ToString("X16")) + " inworld=" + (g.InWorld ? 1 : 0)
                    + " pos=" + p.x.ToString("F1") + "," + p.y.ToString("F1") + "," + p.z.ToString("F1") + "]";
            }
            r += " n=" + n;
            DiagLine(r);
            return r;
        }

        // J4 proof (queue j4-horsejump-ap): loaded horse jumps and how many have a connecting jump; reads only
        static string CbJumpLinks()
        {
            Type hj = typeof(Sims3.Gameplay.Objects.HobbiesSkills.HorseJump);
            System.Reflection.FieldInfo prev = hj.GetField("mPreviousConnectingJump", kCbAny), next = hj.GetField("mNextConnectingJump", kCbAny);
            int n = 0, linked = 0;
            foreach (Sims3.Gameplay.Objects.HobbiesSkills.HorseJump j in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.HobbiesSkills.HorseJump>())
            {
                if (j == null || j.HasBeenDestroyed) continue;
                n++;
                if (prev.GetValue(j) != null || next.GetValue(j) != null) linked++;
            }
            string r = "cloudedborn: jumplinks n=" + n + " linked=" + linked;
            DiagLine(r);
            return r;
        }

        // the save barrier's snapshot (CloudedSaveBarrier.cs SbSnapshot) calls this right before EA's write, after the settle: the
        // list rows are the counts EA writes (docs/370 §212: staged before the page-in, EA 1208w China listed 0xADE500295BB04C30 at 7
        // of the 45 objects saved); never blocks or refuses the save
        static void CslStageStep(string why)
        {
            try { if (CslNative() && ShortcutOn("cloudedsaveload") && ShortcutOn("cloudedborn")) CslStage(); }
            catch (Exception x) { ShortcutLog("cloudedsaveload: stage at " + why + " threw " + x.GetType().Name); }
        }
    }
}
