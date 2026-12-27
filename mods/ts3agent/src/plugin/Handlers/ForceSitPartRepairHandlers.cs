using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Plumbing;

namespace Ts3Agent
{
    // sitpartrepair_force {kind: "tub"|"fountain"} (repro sitpartrepair-force, docs/2120), all in one call:
    //   picks a Bathtub (or FountainSittable) in the world whose sittable component has parts, none in use, and whose
    //   OnLoad is the base class's own (the swapped method); empties the stored part list (the state EA's OnLoad repair
    //   was written for); calls EA's OnLoad(); counts the stored parts; then puts the object's original entries back,
    //   whatever the arm did.
    //   answer: line "sitpartrepair force (switch on|off): <object>, parts <n>, after an emptied list and OnLoad <n>; would
    //   <n>, fixed <n>, errors <n>; verdict: BROKEN|FIXED|NOBUG" and the deltas.
    //   BROKEN = the list stayed empty and would (28508) up; FIXED = every part back and fixed (28509) up.
    public static partial class Handlers
    {
        const int kSpfWould = 28508, kSpfFixed = 28509, kSpfErr = 28510;

        static void RegisterForceSitPartRepair() { Dispatcher.Register("sitpartrepair_force", ForceSitPartRepair); }

        static bool SpfUsable(GameObject o, Type owner)
        {
            if (o == null || o.HasBeenDestroyed || o.InUse) return false;
            // a subclass with its own OnLoad may never reach the swapped one (a swapped method's DeclaringType is the hook class)
            for (Type t = o.GetType(); t != null && t != owner; t = t.BaseType)
                if (t.GetMethod("OnLoad", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null) != null) return false;
            SittableComponent s = o.Sittable;
            Dictionary<PartArea, PartData> stored = s == null ? null : ((PartComponent)s).PartDataList;
            if (stored == null || stored.Count == 0) return false;
            foreach (PartData p in stored.Values) if (p == null || p.InUse || p.ContainedSim != null) return false;
            return true;
        }

        static object ForceSitPartRepair(Args a)
        {
            RequireLive();
            string kind = a.Str("kind", "tub");
            if (kind != "tub" && kind != "fountain") throw new McpException("sitpartrepair_force: kind tub|fountain");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSpfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without SitPartRepair.cs counters)");
            GameObject obj = null;
            int seen = 0;
            if (kind == "tub") { foreach (Bathtub b in Queries.GetObjects<Bathtub>()) { seen++; if (SpfUsable(b, typeof(Bathtub))) { obj = b; break; } } }
            else { foreach (FountainSittable f in Queries.GetObjects<FountainSittable>()) { seen++; if (SpfUsable(f, typeof(FountainSittable))) { obj = f; break; } } }
            if (obj == null) throw new McpException("sitpartrepair_force: no free " + kind + " with sit parts and the base OnLoad in this world (" + seen + " seen)");
            Dictionary<PartArea, PartData> stored = ((PartComponent)obj.Sittable).PartDataList;
            Dictionary<PartArea, PartData> saved = new Dictionary<PartArea, PartData>(stored);
            int w0 = c[kSpfWould], f0 = c[kSpfFixed], e0 = c[kSpfErr], after;
            stored.Clear();
            try { obj.OnLoad(); after = stored.Count; }
            finally
            {
                stored.Clear();
                foreach (KeyValuePair<PartArea, PartData> kv in saved) stored.Add(kv.Key, kv.Value);
            }
            int would = c[kSpfWould] - w0, fixd = c[kSpfFixed] - f0, err = c[kSpfErr] - e0;
            bool? on = ModOn("sitpartrepair");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && after == 0 ? "BROKEN" : fixd > 0 && would == 0 && after == saved.Count ? "FIXED" : "NOBUG";
            Dictionary<string, object> r = Util.Obj();
            r["line"] = "sitpartrepair force (switch " + (on == true ? "on" : "off") + "): " + Util.ObjectName(obj) + " (" + obj.GetType().Name + "), parts " + saved.Count
                + ", after an emptied list and OnLoad " + after + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["parts"] = saved.Count; r["parts_after"] = after; r["would_" + kSpfWould] = would; r["fixed_" + kSpfFixed] = fixd; r["errors_" + kSpfErr] = err; r["verdict"] = verdict;
            return r;
        }
    }
}
