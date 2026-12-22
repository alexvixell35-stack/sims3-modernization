using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;

namespace Ts3Agent
{
    // lockeymemo_force (repro lockeymemo-force, docs/4407): every pie item name builds its tuned localization key again
    // (StringBuilder + native StringTable.HasLocalizedString per base type), twice per item. With the memo, a repeat key
    // is returned from the first.
    //   {op: "setup"}   actor = the active Sim, target = an object with interactions on its lot. Remembers the counters.
    //   {op: "trigger"} Ts3Fixes.Fixes.LocKeyMemoProbe(actor, target): for each tuned pair of EA's
    //                   target.GetAllInteractionsForActor(actor), the key asked twice (as the pie menu's two name calls),
    //                   then EA's fresh answer with the memo bypassed (a different answer counts as an error).
    //   {op: "read"}    line "lockeymemo force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = repeat keys built again (would up); FIXED = repeats from the memo (fixed up), no mismatches.
    //   {op: "undo"}    clears the remembered state (setup changes nothing).
    public static partial class Handlers
    {
        static void RegisterForceLocKeyMemo() { Dispatcher.Register("lockeymemo_force", ForceLocKeyMemo); }

        static Sim sLkmfActor;
        static GameObject sLkmfTarget;
        static int[] sLkmfBase, sLkmfAfter;
        static string sLkmfProbe;
        const int kLkmfFixed = 40070, kLkmfHh = 40071, kLkmfErr = 40072, kLkmfWould = 40073;

        static int[] LkmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kLkmfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo LkmfFixesMethod(string name)
        {
            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = asm.GetType("Ts3Fixes.Fixes");
                if (t == null) continue;
                MethodInfo m = t.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (m != null) return m;
            }
            throw new McpException("Ts3Fixes.Fixes." + name + " not found (ts3fixes not loaded, or an older package)");
        }

        static object ForceLocKeyMemo(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sLkmfActor = Sim.ActiveActor; sLkmfTarget = null; sLkmfAfter = null; sLkmfProbe = null;
                if (sLkmfActor == null) throw new McpException("lockeymemo_force: no active Sim");
                if (sLkmfActor.LotCurrent == null) throw new McpException("lockeymemo_force: active Sim not on a lot");
                foreach (GameObject o in sLkmfActor.LotCurrent.GetObjects<GameObject>())
                {
                    if (o == null || o is Sim || o.HasBeenDestroyed || !o.InWorld || o.Interactions == null || o.Interactions.Count == 0) continue;
                    sLkmfTarget = o; break;
                }
                if (sLkmfTarget == null) throw new McpException("lockeymemo_force: no object with interactions on the active Sim's lot");
                sLkmfBase = (int[])LkmfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["actor"] = sLkmfActor.FullName; r["target"] = sLkmfTarget.GetType().Name;
                return r;
            }
            if (op == "undo") { sLkmfActor = null; sLkmfTarget = null; sLkmfAfter = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sLkmfTarget == null || sLkmfBase == null) throw new McpException("lockeymemo_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = LkmfFixesMethod("LocKeyMemoProbe");
                sLkmfBase = (int[])LkmfCounters().Clone();
                sLkmfProbe = m.Invoke(null, new object[] { sLkmfActor, sLkmfTarget }) as string;
                sLkmfAfter = (int[])LkmfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["probe"] = sLkmfProbe;
                return t;
            }
            if (op != "read") throw new McpException("lockeymemo_force: op setup|trigger|read|undo");
            if (sLkmfAfter == null) throw new McpException("lockeymemo_force: run op trigger before read");
            int[] c = sLkmfAfter;
            int would = c[kLkmfWould] - sLkmfBase[kLkmfWould], fx = c[kLkmfFixed] - sLkmfBase[kLkmfFixed] + c[kLkmfHh] - sLkmfBase[kLkmfHh], err = c[kLkmfErr] - sLkmfBase[kLkmfErr];
            bool? on = ModOn("lockeymemo");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fx == 0 ? "BROKEN" : fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "lockeymemo force (switch " + (on == true ? "on" : "off") + "): " + sLkmfActor.FullName + " -> " + sLkmfTarget.GetType().Name + ", " + sLkmfProbe
                + "; repeat keys built again " + would + ", from the memo " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_40073"] = would; res["fixed_40070_40071"] = fx; res["errors_40072"] = err;
            return res;
        }
    }
}
