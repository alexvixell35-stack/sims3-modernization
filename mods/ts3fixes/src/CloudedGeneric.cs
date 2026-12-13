using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/376 GC-2 + GC-3 (kCloudedGenericClass, default off; rule §11 "clouded = away"): the live fact collector behind
    // CloudedCore.BehaviourOf. An object whose class chain leaves EA's catalogue (store, CC, script mods) is judged by what it has
    // registered, not by its assembly:
    //   household / busy: Sims using, referencing or holding it (HouseholdExempt: household, selected or unknown scope);
    //   B1/B2 alarms: every live timer of the world and lot alarm managers whose ObjectRef or callback target is the object (or a
    //     component of it); catch-up list = Known, target on the object's lot = Local, anything else = Out;
    //   B3 listeners: EventTracker listeners keyed on its id, targeting it, or whose delegate targets it;
    //   B4 World events: subscribers of World's static delegates except the lot-local list (M3, CloudedCore.LotLocalEvent);
    //   B5 task: an IScriptLogic held in an instance field of a non-catalogue class level;
    //   M4 static ref (re-cloud only): a static field of any loaded assembly holding the object.
    // Unreadable reflection fails closed (pin). Per-object facts are live; alarm / listener / event / static maps are one walk per
    // sim tick and per mark (GnSnapReset). Logs: cloudedgeneric: type=<T> asm=<A> bucket=<B>[ pin=<why>] obj=0x<id>.
    public static partial class Fixes
    {
        internal static bool GnOn() { return ShortcutOn("cloudedborn") && Instantiator.kCloudedGenericClass; }

        // a class level below GameObject comes from outside EA's catalogue assemblies
        internal static bool GnForeign(Type type) { return GnAsm(type) != null; }
        static string GnAsm(Type type)
        {
            for (Type t = type; t != null && t != typeof(GameObject) && t != typeof(object); t = t.BaseType)
            {
                string a = t.Assembly.GetName().Name;
                if (Array.IndexOf(kCldGameplay, a) < 0) return a;
            }
            return null;
        }

        // M4: assemblies whose statics the scans read (framework assemblies hold no game objects)
        static readonly Dictionary<Assembly, bool> sGnScannable = new Dictionary<Assembly, bool>();
        internal static bool GnScannable(Assembly a)
        {
            bool ok;
            if (sGnScannable.TryGetValue(a, out ok)) return ok;
            string n = a.GetName().Name;
            ok = CloudedGenericCore.ScannableName(n);
            if (ok) { try { a.GetTypes(); } catch (Exception) { ok = false; } }   // a mod with a broken reference: skipped, never throws later
            sGnScannable[a] = ok;
            return ok;
        }

        static long sGnSnapAt = long.MinValue;
        static string sGnSnapFail;
        static readonly Dictionary<object, List<Delegate>> sGnAlarms = new Dictionary<object, List<Delegate>>();
        static readonly Dictionary<object, int> sGnListen = new Dictionary<object, int>();
        static readonly Dictionary<ulong, int> sGnListenKey = new Dictionary<ulong, int>();
        static readonly Dictionary<object, string> sGnWorld = new Dictionary<object, string>();
        static Dictionary<ulong, string> sGnStatics;
        static string sGnStaticFail;   // a class whose init state could not be read: every re-cloud static check pins
        static readonly RecloudCore.FieldScan sGnStaticScan = new RecloudCore.FieldScan();
        static readonly Dictionary<Type, bool> sGnLogged = new Dictionary<Type, bool>();
        static readonly Dictionary<Type, List<FieldInfo>> sGnTaskFields = new Dictionary<Type, List<FieldInfo>>();
        static int sGnPinLines;
        const int kGnPinLinesMax = 200;   // per mark; the first line per type is always written

        internal static void GnSnapReset() { sGnSnapAt = long.MinValue; sGnStatics = null; sGnStaticFail = null; sGnPinLines = 0; }

        // the object a delegate target stands for: a component's owner, else itself
        static object GnHolder(object target) { ObjectComponent c = target as ObjectComponent; return c != null && c.Owner != null ? (object)c.Owner : target; }
        static void GnAdd(Dictionary<object, List<Delegate>> m, object k, Delegate cb)
        {
            if (k == null) return;
            List<Delegate> l;
            if (!m.TryGetValue(k, out l)) m[k] = l = new List<Delegate>();
            if (l.IndexOf(cb) < 0) l.Add(cb);
        }
        static void GnCount(Dictionary<object, int> m, object k) { if (k == null) return; int n; m.TryGetValue(k, out n); m[k] = n + 1; }

        static void GnSnap()
        {
            long now = SimClock.CurrentTicks;
            if (now == sGnSnapAt) return;
            sGnSnapAt = now; sGnSnapFail = null; sGnStatics = null; sGnStaticFail = null;
            sGnAlarms.Clear(); sGnListen.Clear(); sGnListenKey.Clear(); sGnWorld.Clear();
            try
            {
                // B1/B2: one walk of every alarm manager (world + each lot)
                if (!CxReflect()) { sGnSnapFail = "alarm reflection"; return; }
                List<AlarmManager> mgrs = new List<AlarmManager>();
                if (AlarmManager.Global != null) mgrs.Add(AlarmManager.Global);
                foreach (Lot lot in LotManager.AllLots) if (lot != null && lot.AlarmManager != null && mgrs.IndexOf(lot.AlarmManager) < 0) mgrs.Add(lot.AlarmManager);
                foreach (AlarmManager mgr in mgrs)
                {
                    IDictionary timers = sCxTimers.GetValue(mgr) as IDictionary;
                    if (timers == null) { sGnSnapFail = "alarm timers"; return; }
                    foreach (DictionaryEntry e in timers)
                    {
                        IList ts = e.Value as IList;
                        if (ts == null) continue;
                        foreach (object t in ts)
                        {
                            if (t == null || (bool)sCxCleared.GetValue(t, null)) continue;
                            Delegate cb = sCxCb.GetValue(t) as Delegate;
                            if (cb == null) continue;
                            GnAdd(sGnAlarms, sCxOwner.GetValue(t), cb);
                            if (cb.Target != null) { GnAdd(sGnAlarms, cb.Target, cb); GnAdd(sGnAlarms, GnHolder(cb.Target), cb); }
                        }
                    }
                }
                // B3: EventTracker listeners (Dictionary<event id, Dictionary<key, List<EventListener>>>)
                EventTracker et = EventTracker.Instance;
                if (et == null || sSnlListeners == null) { sGnSnapFail = "event tracker"; return; }
                IDictionary byEvent = sSnlListeners.GetValue(et) as IDictionary;
                if (byEvent == null) { sGnSnapFail = "event listeners"; return; }
                foreach (DictionaryEntry e in byEvent)
                {
                    IDictionary byKey = e.Value as IDictionary;
                    if (byKey == null) continue;
                    foreach (DictionaryEntry k in byKey)
                    {
                        IList ls = k.Value as IList;
                        if (ls == null) continue;
                        foreach (object o in ls)
                        {
                            EventListener l = o as EventListener;
                            if (l == null) continue;
                            if (l.Key != 0) { int n; sGnListenKey.TryGetValue(l.Key, out n); sGnListenKey[l.Key] = n + 1; }
                            GnCount(sGnListen, l.TargetObject);
                            DelegateListener dl = l as DelegateListener;
                            if (dl != null && dl.Delegate != null && dl.Delegate.Target != null && !ReferenceEquals(GnHolder(dl.Delegate.Target), l.TargetObject))
                                GnCount(sGnListen, GnHolder(dl.Delegate.Target));
                        }
                    }
                }
                // B4: World's static delegate fields (public callbacks and private s*EventHandler backing fields)
                foreach (FieldInfo f in typeof(World).GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (!typeof(Delegate).IsAssignableFrom(f.FieldType) || CloudedCore.LotLocalEvent(f.Name)) continue;
                    Delegate d = f.GetValue(null) as Delegate;
                    if (d == null) continue;
                    foreach (Delegate x in d.GetInvocationList())
                        if (x.Target != null)
                        {
                            object h = GnHolder(x.Target);
                            if (!sGnWorld.ContainsKey(h)) sGnWorld[h] = f.Name;
                            if (!sGnWorld.ContainsKey(x.Target)) sGnWorld[x.Target] = f.Name;
                        }
                }
            }
            catch (Exception x) { sGnSnapFail = "snapshot threw " + x.GetType().Name; }
        }

        // M4 (GC-3): every static field of every loaded assembly that can hold a game object: field type IGameObject, or an array /
        // generic collection of them. Read once per snapshot; ids -> "Type.field". shortcut: reading a static runs a mod type's
        // static constructor if it never ran; re-cloud only, switch off by default.
        static bool GnObjType(Type t) { return t != null && typeof(IGameObject).IsAssignableFrom(t); }
        static bool GnStaticKeep(FieldInfo f)
        {
            Type t = f.FieldType;
            if (GnObjType(t)) return true;
            if (t.IsArray) return GnObjType(t.GetElementType());
            if (!t.IsGenericType || !typeof(IEnumerable).IsAssignableFrom(t)) return false;
            foreach (Type a in t.GetGenericArguments()) if (GnObjType(a)) return true;
            return false;
        }
        static string GnStaticOf(GameObject g)
        {
            if (sGnStatics == null)
            {
                sGnStatics = new Dictionary<ulong, string>();
                List<Assembly> asms = new List<Assembly>();
                foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies()) if (GnScannable(a)) asms.Add(a);
                foreach (FieldInfo f in sGnStaticScan.Get(asms.ToArray(), GnStaticKeep))
                {
                    // reading a static runs its class's static constructor if it never ran (a mod's code at a mark): read only
                    // initialised classes; never initialised = defaults only (skip); unknown = every re-cloud pins (fail closed)
                    int ci = GnClassInit(f.DeclaringType);
                    if (ci == 0) continue;
                    if (ci < 0) { sGnStaticFail = "class init unreadable " + f.DeclaringType.FullName; break; }
                    object v = null;
                    try { v = f.GetValue(null); } catch (Exception) { }
                    if (v == null) continue;
                    string name = f.DeclaringType.FullName + "." + f.Name;
                    IGameObject one = v as IGameObject;
                    if (one != null) { GnStaticNote(one, name); continue; }
                    IDictionary dict = v as IDictionary;
                    IEnumerable all = dict != null ? (IEnumerable)dict.Values : v as IEnumerable;
                    if (dict != null) foreach (object k in dict.Keys) GnStaticNote(k as IGameObject, name);
                    int n = 0;
                    if (all != null) foreach (object o in all) { if (++n > 4096) break; GnStaticNote(o as IGameObject, name); }
                }
            }
            string r;
            if (sGnStaticFail != null) return sGnStaticFail;
            return sGnStatics.TryGetValue(g.ObjectId.Value, out r) ? r : null;
        }
        // 1 = class init ran (or no static constructor: nothing to run), 0 = never ran, -1 = unknown. Mono's own state:
        // Type.TypeHandle.Value = MonoType* [verified I-671-3: 0xE7AB60 -> 0xE70D50] -> MonoClass* -> runtime info -> vtable initialized bit
        // (CloudedCore.MonoClassInit, offsets from native satb.cpp, verified there for this Mono build).
        static int GnClassInit(Type t)
        {
            if (t == null) return -1;
            if (t.TypeInitializer == null) return 1;
            try { return CloudedCore.MonoClassInit(t.TypeHandle.Value.ToInt32(), delegate(int a) { return System.Runtime.InteropServices.Marshal.ReadInt32(new IntPtr(a)); }); }
            catch (Exception) { return -1; }
        }
        static void GnStaticNote(IGameObject o, string name) { if (o != null && !sGnStatics.ContainsKey(o.ObjectId.Value)) sGnStatics[o.ObjectId.Value] = name; }

        // B5: instance fields of the non-catalogue class levels that can hold a task (not a game object)
        static List<FieldInfo> GnTaskFields(Type type)
        {
            List<FieldInfo> r;
            if (sGnTaskFields.TryGetValue(type, out r)) return r;
            r = new List<FieldInfo>();
            for (Type t = type; t != null && t != typeof(GameObject) && t != typeof(object); t = t.BaseType)
            {
                if (Array.IndexOf(kCldGameplay, t.Assembly.GetName().Name) >= 0) continue;
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    Type ft = f.FieldType;
                    if (ft.IsValueType || ft == typeof(string) || typeof(GameObject).IsAssignableFrom(ft)) continue;
                    if (typeof(IScriptLogic).IsAssignableFrom(ft) || ft == typeof(object) || ft.IsInterface) r.Add(f);   // value tested per object
                }
            }
            sGnTaskFields[type] = r;
            return r;
        }

        static readonly CloudedGenericCore.Is<Sim> sGnExempt = HouseholdExempt;
        static readonly CloudedGenericCore.Up<IGameObject> sGnUp = delegate(IGameObject q) { return q.Parent; };
        static readonly CloudedGenericCore.Is<IGameObject> sGnIsSim = delegate(IGameObject q) { return q is Sim; };
        static readonly CloudedGenericCore.Is<IGameObject> sGnObjExempt = delegate(IGameObject q) { return HouseholdExempt((Sim)q); };
        static void GnSims(List<Sim> l, CloudedCore.BehaviourFacts f)
        {
            CloudedGenericCore.Sims(l, sGnExempt, f);
        }

        static CloudedCore.BehaviourFacts GnFacts(GameObject g, Lot lot, bool recloud)
        {
            CloudedCore.BehaviourFacts f = new CloudedCore.BehaviourFacts();
            f.Recloud = recloud;
            f.CatchUpOn = CxOn(); f.ParkOn = ApOn();
            GnSims(g.ActorsUsingMe, f); GnSims(g.ReferenceList, f); GnSims(g.RoutingReferenceList, f);
            if (g.InUse) f.Busy = true;
            CloudedGenericCore.Parents(g.Parent, sGnUp, sGnIsSim, sGnObjExempt, f);
            Sim inv = g.ItemComp != null && g.ItemComp.InventoryParent != null ? g.ItemComp.InventoryParent.Owner as Sim : null;
            CloudedGenericCore.Holder(inv, sGnExempt, f);
            GnSnap();
            if (sGnSnapFail != null) { f.Unreadable = true; f.Why = sGnSnapFail; return f; }
            List<Delegate> cbs;
            if (sGnAlarms.TryGetValue(g, out cbs))
                foreach (Delegate cb in cbs)
                {
                    // GC-9 (CloudedAlarmPark.cs): local = target on this object / lot (never a Sim) and, with alarm park on, a
                    // callback whose code reaches nothing outside the lot; with park off a local alarm pins anyway (no IL walk)
                    // a static callback, a Sim or another lot's target, or code reaching outside the lot = out
                    CloudedGenericCore.CountAlarm(f, CloudedGenericCore.Alarm(CxAllowed(cb) != null, ApTargetLocal(cb.Target, g, lot), f.ParkOn, delegate { return ApReach(cb) == null; }));
                }
            int n;
            if (sGnListen.TryGetValue(g, out n)) f.Listeners += n;
            if (sGnListenKey.TryGetValue(g.ObjectId.Value, out n)) f.Listeners += n;
            string w;
            if (sGnWorld.TryGetValue(g, out w)) f.WorldEvent = w;
            foreach (FieldInfo fi in GnTaskFields(g.GetType()))
            {
                object v = fi.GetValue(g);
                if (v is IScriptLogic && !(v is GameObject)) { f.TaskField = fi.DeclaringType.Name + "." + fi.Name; break; }
            }
            if (recloud) f.StaticRef = GnStaticOf(g);
            return f;
        }

        // the verdict for one non-catalogue object on lot (the mark: its current lot; re-cloud: the lot paged out)
        internal static CloudedCore.Behaviour GnJudge(GameObject g, Lot lot, bool recloud)
        {
            CloudedCore.BehaviourFacts f;
            try { f = GnFacts(g, lot, recloud); }
            catch (Exception x) { f = new CloudedCore.BehaviourFacts(); f.Unreadable = true; f.Why = "threw " + x.GetType().Name; }
            CloudedCore.Behaviour b = CloudedCore.BehaviourOf(f);
            Type t = g.GetType();
            bool first = !sGnLogged.ContainsKey(t);
            if (CloudedGenericCore.LogLine(first, b.Pins, sGnPinLines, kGnPinLinesMax))
            {
                sGnLogged[t] = true;
                if (!first) sGnPinLines++;
                DiagLine(CloudedCore.BehaviourLine(t.FullName, GnAsm(t) ?? "?", b) + " obj=0x" + g.ObjectId.Value.ToString("X16") + (recloud ? " recloud" : ""));
            }
            return b;
        }
    }
}
