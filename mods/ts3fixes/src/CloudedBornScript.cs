using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Born script state (docs/370 §64.5, switch kCloudedBornScriptState, default off; native [Clouded] KeepScriptState=1).
    // EA binds each world-file lot object to its saved script record by stream index in one drain before EndLoadObjects (V-660-71);
    // a born lot's records are never bound, and its page-in queues the same indexes but never drains (I-660-73), so those objects
    // came back with no saved state. Generic fix, exact for deterministic state:
    //  - capture: a sentinel IPersistPostLoad put into the world-file reader's table (ObjectGroupLoaded, inside BeginLoadObjects)
    //    runs last in EndLoadObjects' ExecutePostLoads, after every bind and before the reader is dropped: every game-object logic
    //    no proxy bound is held by stream index (memory only, no mod data in saves). Kept only for a new game (world-file reader);
    //  - orphan alarms: timers whose owner or callback target is a held logic (Moonlight Falls' urn ghost alarms) leave the
    //    AlarmManager at the world load (cloned, same absolute time) and come back when that logic is bound;
    //  - page-in: native records the (object id, stream index) pairs the lot's layer queued; each held index is bound to its object
    //    through EA's post-load add (new proxy, Init(postLoad: true)), as the world load would have; the hold entry is freed;
    //  - save: nothing pages in (§64.6: the old all-lots page-in drained the cloud and bound nothing); the held count is logged.
    // Sims are not touched: Sim logics live in households and are bound at the world load; only proxy-less lot object records are held.
    public static partial class Fixes
    {
        static bool BsOn() { return CbLive() && Instantiator.kCloudedBornScriptState; }

        sealed class BsRefEq : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) { return ReferenceEquals(a, b); }
            public int GetHashCode(object o) { return RuntimeHelpers.GetHashCode(o); }
        }

        // by world-file stream index until its page-in; bounded by the world file's records
        static readonly Dictionary<int, GameObject> sBsHeld = new Dictionary<int, GameObject>();
        static readonly Dictionary<object, List<object>> sBsAlarms = new Dictionary<object, List<object>>(new BsRefEq());
        static readonly Dictionary<object, ulong> sBsServed = new Dictionary<object, ulong>(new BsRefEq());   // urn logic -> dead Sim id served from sCiHeld
        static readonly List<ulong> sBsBound = new List<ulong>();
        static object sBsReader;
        static int sBsCaptured, sBsFail, sBsAlarmBack;

        static readonly Type sBsLsmT = Type.GetType("ScriptCore.LoadSaveManager, ScriptCore");
        static readonly FieldInfo sBsReaderF = sBsLsmT == null ? null : sBsLsmT.GetField("mObjectGroupReader", BindingFlags.Static | BindingFlags.NonPublic);
        static readonly Type sBsTimerT = typeof(AlarmManager).GetNestedType("Timer", BindingFlags.NonPublic);
        static readonly FieldInfo sBsQueueF = typeof(AlarmManager).GetField("mTimerQueue", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly MethodInfo sBsAddM = typeof(AlarmManager).GetMethod("InternalAddAlarm", BindingFlags.Instance | BindingFlags.NonPublic);

        sealed class BsSentinel : IPersistPostLoad
        {
            public void PersistPostLoad() { try { BsCapture(); } catch (Exception x) { sBsFail++; DiagLine("bornscript: capture threw " + x.GetType().Name); } }
        }

        static void BsReset()
        {
            foreach (KeyValuePair<object, ulong> kv in sBsServed) sCiHeld.Remove(kv.Value);
            sBsHeld.Clear(); sBsAlarms.Clear(); sBsServed.Clear(); sBsBound.Clear(); sBsReader = null;
            sBsCaptured = sBsFail = sBsAlarmBack = 0;
        }

        // inside BeginLoadObjects: one extra table holding the sentinel, so ExecutePostLoads reaches it after every record
        static void BsGroupLoaded(IScriptObjectGroup group)
        {
            if (!BsOn() || sBsReaderF == null) return;
            try
            {
                object r = sBsReaderF.GetValue(null);
                if (r == null || ReferenceEquals(r, sBsReader)) return;
                FieldInfo tf = r.GetType().GetField("mObjectTables", BindingFlags.Instance | BindingFlags.NonPublic);
                object[][] t = tf == null ? null : tf.GetValue(r) as object[][];
                if (t == null) return;
                object[][] n = new object[t.Length + 1][];
                Array.Copy(t, n, t.Length);
                n[t.Length] = new object[] { new BsSentinel() };
                tf.SetValue(r, n);
                sBsReader = r;
            }
            catch (Exception x) { sBsFail++; DiagLine("bornscript: sentinel threw " + x.GetType().Name); }
        }

        static void BsCapture()
        {
            BsReset();
            if (!BsOn() || CloudedIc.Count() <= 0) return;   // no born lot in this load: nothing is stranded by us
            object r = sBsReaderF == null ? null : sBsReaderF.GetValue(null);
            if (r == null) return;
            PropertyInfo cnt = r.GetType().GetProperty("Count"), item = r.GetType().GetProperty("Item");   // swapped-ok: the object group reader, not ScriptCore.ReferenceHashtable (RefTable.cs swaps only that get_Item)
            int n = (int)cnt.GetValue(r, null);
            object[] ix = new object[1];
            for (int i = 0; i < n; i++)
            {
                ix[0] = i;
                GameObject g = item.GetValue(r, ix) as GameObject;
                if (!CloudedIdentityCore.ScriptHold(g != null, g is Sims3.Gameplay.Actors.Sim, g != null && g.Proxy != null)) continue;
                sBsHeld[i] = g;
            }
            sBsCaptured = sBsHeld.Count;
        }

        // CbWorldLoaded: keep the hold only for a world-file load (a save's indexes are not the world file's); park orphan alarms
        static void BsWorldLoaded(int bornLots)
        {
            if (!BsOn() || bornLots <= 0 || !Sims3.Gameplay.GameStates.IsNewGame) { if (sBsHeld.Count > 0) DiagLine("bornscript: hold dropped " + sBsHeld.Count + " (not a born new game)"); BsReset(); return; }
            int parked = 0;
            if (sBsHeld.Count > 0 && sBsQueueF != null && sBsAddM != null && sBsTimerT != null)
            {
                Dictionary<object, bool> held = new Dictionary<object, bool>(new BsRefEq());
                foreach (GameObject g in sBsHeld.Values) held[g] = true;
                FieldInfo cbF = sBsTimerT.GetField("CallBack"), ownF = sBsTimerT.GetField("ObjectRef");
                FieldInfo hF = sBsTimerT.GetField("Handle");
                FieldInfo[] all = sBsTimerT.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                AlarmManager am = AlarmManager.Global;
                List<object> hit = new List<object>();
                foreach (object t in (IEnumerable)sBsQueueF.GetValue(am))
                {
                    Delegate cb = cbF.GetValue(t) as Delegate; object own = ownF.GetValue(t);
                    if (CloudedIdentityCore.AlarmPark(own != null && held.ContainsKey(own), cb != null && cb.Target != null && held.ContainsKey(cb.Target))) hit.Add(t);
                }
                foreach (object t in hit)
                {
                    Delegate cb = cbF.GetValue(t) as Delegate; object own = ownF.GetValue(t);
                    object key = own != null && held.ContainsKey(own) ? own : cb.Target;
                    // field copy, not Timer.Clone / InternalRemoveAlarm: ts3fixes swaps methods of those names (swapinvoke check)
                    object c = Activator.CreateInstance(sBsTimerT, true);
                    foreach (FieldInfo fi in all) fi.SetValue(c, fi.GetValue(t));
                    List<object> l; if (!sBsAlarms.TryGetValue(key, out l)) sBsAlarms[key] = l = new List<object>();
                    l.Add(c); parked++;
                }
                foreach (object t in hit) am.RemoveAlarm((AlarmHandle)hF.GetValue(t));   // after every copy: one handle may hold several timers
            }
            // born cemeteries: a held urn's dead Sim stays served by the §65.9 lookups until the urn is bound (duplicate guard as §71.6)
            if (BuOn())
            {
                Dictionary<ulong, bool> live = new Dictionary<ulong, bool>();
                foreach (Urnstone u in Sims3.Gameplay.Queries.GetObjects<Urnstone>()) if (u != null && u.DeadSimsDescription != null) live[u.DeadSimsDescription.SimDescriptionId] = true;
                foreach (GameObject g in sBsHeld.Values)
                {
                    Urnstone u = g as Urnstone;
                    if (u == null || u.DeadSimsDescription == null) continue;
                    ulong id = u.DeadSimsDescription.SimDescriptionId;
                    if (CloudedIdentityCore.BornHold(sCiHeld.ContainsKey(id), live.ContainsKey(id)) != null) continue;
                    sCiHeld[id] = u.DeadSimsDescription; sBsServed[u] = id;
                }
            }
            string l2 = "bornscript: world load held " + sBsHeld.Count + " alarms parked " + parked + " urns served " + sBsServed.Count + " failed " + sBsFail;
            ShortcutLog(l2); DiagLine(l2);
            if (sBsHeld.Count > 0)   // §64.6: which records are held (class x count, by stream index order)
            {
                Dictionary<string, int> cls = new Dictionary<string, int>();
                foreach (GameObject g in sBsHeld.Values) { string c = g.GetType().Name; int k; cls.TryGetValue(c, out k); cls[c] = k + 1; }
                System.Text.StringBuilder sb = new System.Text.StringBuilder("bornscript: held classes");
                foreach (KeyValuePair<string, int> kv in cls) sb.Append(' ').Append(kv.Key).Append('x').Append(kv.Value);
                CbDiag(sb.ToString());
            }
        }

        static int BsParkedAlarms() { int n = 0; foreach (List<object> l in sBsAlarms.Values) n += l.Count; return n; }

        // held urns whose ghost alarm is parked (BuUrnsOp counts them as the vanilla reference does)
        static int BsHeldUrnAlarms()
        {
            int n = 0;
            foreach (GameObject g in sBsHeld.Values) if (g is Urnstone && sBsAlarms.ContainsKey(g) && sCiGhostAlarm != null && (AlarmHandle)sCiGhostAlarm.GetValue(g) != AlarmHandle.kInvalidHandle) n++;
            return n;
        }

        // after the native page-in of lot id: bind each queued (id, index) whose index is held
        static void BsBind(ulong lot)
        {
            if (!BsOn()) return;
            int n = CloudedIc.ScriptPairs();
            if (n < 0) { if (n < -1 && sBsHeld.Count > 0) DiagLine("bornscript: lot=0x" + lot.ToString("X16") + " not bound (" + (n == -2 ? "refill" : "page file") + ")"); return; }
            int bound = 0, miss = 0;
            for (int i = 0; i < n; i++)
            {
                int index = (int)CloudedIc.ScriptPair(i, 2);
                ulong id = ((ulong)CloudedIc.ScriptPair(i, 1) << 32) | CloudedIc.ScriptPair(i, 0);
                GameObject logic;
                if (!CloudedIdentityCore.ScriptBind(sBsHeld.TryGetValue(index, out logic), false, false)) { miss++; continue; }
                // still held until the bind worked: a failed one is tried again at the next page-in
                try
                {
                    if (GameObject.GetObject<GameObject>(new ObjectGuid(id)) != null) { sBsHeld.Remove(index); sBsFail++; DiagLine("bornscript: obj=0x" + id.ToString("X16") + " already has a logic"); continue; }
                    ObjectGuid got = Simulator.AddObjectPostLoad(logic, new ObjectGuid(id));   // new proxy, SetLogic(postLoad: true) -> Init(true)
                    if (got.Value != id) { sBsFail++; DiagLine("bornscript: obj=0x" + id.ToString("X16") + " add returned 0x" + got.Value.ToString("X16")); if (got.Value == 0) continue; }   // attached under another id: never attach it twice
                    sBsHeld.Remove(index);
                    List<object> al;
                    if (sBsAlarms.TryGetValue(logic, out al))
                    {
                        foreach (object t in al) { sBsAddM.Invoke(AlarmManager.Global, new object[] { t }); sBsAlarmBack++; }
                        sBsAlarms.Remove(logic);
                    }
                    ulong desc;
                    if (sBsServed.TryGetValue(logic, out desc)) { sCiHeld.Remove(desc); sBsServed.Remove(logic); }
                    sBsBound.Add(got.Value); bound++;
                }
                catch (Sims3.SimIFace.ResetException) { throw; }
                catch (Exception x) { sBsFail++; DiagLine("bornscript: bind threw " + x.GetType().Name + " obj=0x" + id.ToString("X16")); }
            }
            if (n > 0) CbDiag("bornscript: lot=0x" + lot.ToString("X16") + " queued " + n + " bound " + bound + " not held " + miss + " held left " + sBsHeld.Count);
        }

        // DisposeSaveHook, before EA writes. docs/370 §64.6: no page-in. Paging every born lot in drained the cloud at each save and
        // bound nothing (66 logs 12-06/07: 659 page-ins queued 0 pairs, held N -> N at every save): the held records belong to no lot
        // a page-in reaches. A held logic has no object, so the save writes none for it; its lot stays born, saved empty with the
        // world file's records (§9 manifest), as every other born lot. Fail-fast: a queue forbids "lots=[1-9]" (a drain is back).
        // shortcut: a held record that is on a still-born lot reloads without its saved state; a mark-time index -> lot map would let
        // the save page in exactly those lots (§64.3 upper bound: Starlight Shores 29, Sunset Valley 4, the rest 0).
        static void BsSavePageIn()
        {
            if (!BsOn() || sBsHeld.Count == 0) return;
            DiagLine("bornscript: save page-in held " + sBsHeld.Count + " -> " + sBsHeld.Count + " lots=0 born-left=" + CbCount());
        }
    }
}
