using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/376 §11.11 GC-7 (kCloudedRecloudState, default off, needs kCloudedRecloud): proof of the re-cloud capture for objects of
    // any assembly. The page itself is the capture (EA's per-lot save writer + script save cycle write every persisted field,
    // docs/370 §75.1); this reads, per paged object, the primitive / enum / string fields on EA's own persisted field list
    // (ScriptCore.PersistedClassDB, the list the writer uses) at the page-out and again after the page-in, and names the fields
    // that differ. Read-only: nothing is restored or changed, no Sim is touched (re-cloud never runs on household, selected or
    // unknown-scope lots, RecloudDecide), nothing goes into the save.
    public static partial class Fixes
    {
        const int kRsStateEqual = 6046, kRsStateDiffers = 6047;   // registry fixes-6046
        static bool RsStateOn() { return Instantiator.kCloudedRecloudState; }

        static readonly Dictionary<Type, FieldInfo[]> sRsFields = new Dictionary<Type, FieldInfo[]>();
        static object sRsDb;
        // GetPersistedClass is swapped by CachedReflection (ClassDBHook): MethodInfo.Invoke throws TargetException there
        // (tools/selftest/swapinvoke), a bound delegate runs the swapped body with this = our DB like EA's callers.
        delegate object RsGetFn(Type type, bool requireClassReference);
        static RsGetFn sRsGet;
        static FieldInfo sRsPcFields, sRsPfiInfo;
        static bool sRsInit;

        // EA's persisted fields of the class and its bases, value kinds only (RecloudCore.StateKind); null = unreadable
        static FieldInfo[] RsFields(Type t)
        {
            FieldInfo[] r;
            if (sRsFields.TryGetValue(t, out r)) return r;
            if (!sRsInit)
            {
                sRsInit = true;
                try
                {
                    Assembly sc = typeof(ScriptCore.LoadSaveManager).Assembly;
                    Type db = sc.GetType("ScriptCore.PersistedClassDB"), pc = sc.GetType("ScriptCore.PersistedClass"), pfi = sc.GetType("ScriptCore.PersistedFieldInfo");
                    sRsDb = Activator.CreateInstance(db, true);   // our own class DB: EA's writers keep theirs untouched
                    sRsGet = (RsGetFn)Fixes.Bind(typeof(RsGetFn), sRsDb, db.GetMethod("GetPersistedClass", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic));
                    sRsPcFields = pc.GetField("mFields", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                    sRsPfiInfo = pfi.GetField("mFieldInfo", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                }
                catch (Exception x) { DiagLine("recloud state: persisted class DB not readable (" + x.GetType().Name + ")"); sRsDb = null; }
            }
            if (sRsDb == null || sRsGet == null || sRsPcFields == null || sRsPfiInfo == null) return null;
            List<FieldInfo> l = new List<FieldInfo>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>();
            try
            {
                for (Type b = t; b != null && b != typeof(object); b = b.BaseType)
                {
                    object pc = sRsGet(b, true);
                    if (pc == null) continue;   // EA does not persist this level
                    Array fs = sRsPcFields.GetValue(pc) as Array;
                    if (fs == null) continue;
                    foreach (object e in fs)
                    {
                        FieldInfo f = sRsPfiInfo.GetValue(e) as FieldInfo;
                        if (f == null || f.IsStatic || !RecloudCore.StateKind(f.FieldType) || RecloudCore.RerolledAtStartup(t, f.Name)) continue;
                        string k = f.DeclaringType.FullName + "." + f.Name;
                        if (seen.ContainsKey(k)) continue;
                        seen[k] = true;
                        l.Add(f);
                    }
                }
            }
            catch (Exception) { l = null; }
            r = l == null ? null : l.ToArray();
            sRsFields[t] = r;
            return r;
        }

        // the vector objects' persisted value fields; null = some class unreadable (the compare then says so, fail closed)
        static Dictionary<string, string> RsCapture(List<ulong> vector)
        {
            Dictionary<string, string> r = new Dictionary<string, string>();
            foreach (ulong o in vector)
            {
                IScriptProxy p = Simulator.GetProxy(new ObjectGuid(o));
                object t = p == null ? null : p.Target;
                if (t == null) continue;   // native-only objects have no script fields
                FieldInfo[] fs = RsFields(t.GetType());
                if (fs == null) return null;
                string pre = o.ToString("X16") + ":";
                foreach (FieldInfo f in fs)
                {
                    object v;
                    try { v = f.GetValue(t); } catch (Exception) { v = "<threw>"; }
                    r[pre + f.DeclaringType.Name + "." + f.Name] = RecloudCore.StateValue(v);
                }
            }
            return r;
        }

        // page-out: null when the switch is off
        static Dictionary<string, string> RsStateOut(List<ulong> vector)
        {
            if (!RsStateOn()) return null;
            try { return RsCapture(vector) ?? new Dictionary<string, string>(); }   // empty + no objects = unreadable at the compare
            catch (Exception) { return new Dictionary<string, string>(); }
        }

        // page-in: the in line's state field ("" when off)
        static string RsStateIn(Dictionary<string, string> was, ulong lot)
        {
            if (was == null) return "";
            int[] c = PatchCounters();
            Dictionary<string, string> now = null;
            try { List<ulong> v = new List<ulong>(); RcCensus(lot, v); now = RsCapture(v); } catch (Exception) { }
            if (now == null || (was.Count == 0 && now.Count > 0)) return " state=unreadable";
            List<string> d = RecloudCore.StateDiff(was, now);
            if (d.Count == 0) { c[kRsStateEqual]++; return " state=equal fields=" + was.Count; }
            c[kRsStateDiffers]++;
            return " state=differs fields=" + was.Count + " n=" + d.Count + " [" + RecloudCore.StateGroups(d, 8) + "]";
        }
    }
}
