using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.Serialization;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // foreigndead_force (repro foreigndead-force, docs/3602): Phone.Call.CanCallForeignSim lets a dead foreign Sim through.
    //   {op: "setup"}   builds a stand-alone foreign Sim record (a MiniSimDescription made without its constructor, so no
    //                   genealogy or relationship is touched and it is never added to the world's list): adult human,
    //                   contactable, dead. The caller is the active Sim. Nothing in the world changes.
    //   {op: "trigger"} EA's CanCallForeignSim(active Sim, that record), the test GetAllValidForeignCallees runs per foreign Sim.
    //   {op: "read"}    line "foreigndead force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = the dead Sim was callable and would counted; FIXED = refused and fixed counted.
    public static partial class Handlers
    {
        static void RegisterForceForeignDead() { Dispatcher.Register("foreigndead_force", ForceForeignDead); }

        static MiniSimDescription sFdfMini;
        static SimDescription sFdfActor;
        static bool sFdfResult;
        static int[] sFdfBase, sFdfAfter;
        const int kFdfWould = 35220, kFdfFixed = 35221, kFdfErr = 35222;
        const BindingFlags kFdfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static int[] FdfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kFdfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void FdfSet(object o, string field, object v)
        {
            FieldInfo f = typeof(MiniSimDescription).GetField(field, kFdfAll);
            if (f == null) throw new McpException("foreigndead_force: MiniSimDescription." + field + " not found");
            f.SetValue(o, f.FieldType.IsEnum && !(v.GetType().IsEnum) ? Enum.ToObject(f.FieldType, v) : v);
        }

        static object ForceForeignDead(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                Sim active = Sim.ActiveActor;
                if (active == null || active.SimDescription == null) throw new McpException("foreigndead_force: no active Sim");
                sFdfActor = active.SimDescription;
                object m = FormatterServices.GetUninitializedObject(typeof(MiniSimDescription));
                FdfSet(m, "mAgeGenderFlags", CASAgeGenderFlags.Adult | CASAgeGenderFlags.Human | CASAgeGenderFlags.Male);
                FdfSet(m, "mStatusFlags", 4u);  // Contactable: dying never clears it
                FdfSet(m, "mHomeWorld", active.SimDescription.HomeWorld);
                SimDescription.DeathType dt = SimDescription.DeathType.None;
                foreach (SimDescription.DeathType v in Enum.GetValues(typeof(SimDescription.DeathType))) if (v != SimDescription.DeathType.None) { dt = v; break; }
                FdfSet(m, "mDeathStyle", dt);
                sFdfMini = (MiniSimDescription)m;
                sFdfBase = null; sFdfAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["actor"] = active.FullName; r["dead"] = sFdfMini.IsDead; r["contactable"] = sFdfMini.IsContactable; r["death"] = dt.ToString();
                return r;
            }
            if (sFdfMini == null) throw new McpException("foreigndead_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo can = typeof(Phone.Call).GetMethod("CanCallForeignSim", kFdfAll);
                if (can == null) throw new McpException("foreigndead_force: Phone.Call.CanCallForeignSim not found");
                sFdfBase = (int[])FdfCounters().Clone();
                sFdfResult = (bool)can.Invoke(null, new object[] { sFdfActor, sFdfMini });
                sFdfAfter = (int[])FdfCounters().Clone();
                Dictionary<string, object> t = Util.Obj(); t["callable"] = sFdfResult; return t;
            }
            if (op != "read") throw new McpException("foreigndead_force: op setup|trigger|read");
            if (sFdfAfter == null) throw new McpException("foreigndead_force: run op trigger before read");
            int[] c = sFdfAfter;
            int would = c[kFdfWould] - sFdfBase[kFdfWould], fix = c[kFdfFixed] - sFdfBase[kFdfFixed], err = c[kFdfErr] - sFdfBase[kFdfErr];
            bool? on = ModOn("foreigndead");
            string verdict = err > 0 ? "NOBUG" : sFdfResult && would > 0 ? "BROKEN" : !sFdfResult && fix > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "foreigndead force (switch " + (on == true ? "on" : "off") + "): dead contactable foreign adult, caller " + sFdfActor.FullName
                + "; CanCallForeignSim = " + sFdfResult + "; would " + would + ", refused " + fix + ", errors " + err + "; verdict: " + verdict;
            res["would_35220"] = would; res["fixed_35221"] = fix; res["errors_35222"] = err;
            return res;
        }
    }
}
