using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;

namespace Ts3Agent
{
    // cursormemo_force (repro cursormemo-force, docs/4406): with the mouse at rest, the hover cursor asks
    // HudModel.CurrentSimHasValidInteractionsOn for the same object every third UI tick. With the memo, a repeat within
    // 100 ms with the same key is answered from the last one.
    //   {op: "setup"}   actor = the active Sim, target = an object (not a Sim) on the active Sim's lot. Remembers the counters.
    //   {op: "trigger"} Ts3Fixes.Fixes.CursorMemoProbe(target id): two cursor checks back to back (as two OnTick checks with
    //                   the mouse at rest), then EA's answer worked out fresh (a different memo answer counts as an error).
    //   {op: "read"}    line "cursormemo force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = the repeat ran EA's Tests again (would up); FIXED = answered from the memo (fixed up),
    //                   no mismatch.
    //   {op: "undo"}    clears the remembered state (setup changes nothing).
    public static partial class Handlers
    {
        static void RegisterForceCursorMemo() { Dispatcher.Register("cursormemo_force", ForceCursorMemo); }

        static Sim sCmfActor;
        static GameObject sCmfTarget;
        static int[] sCmfBase, sCmfAfter;
        static string sCmfProbe;
        const int kCmfFixed = 40060, kCmfHh = 40061, kCmfErr = 40062, kCmfWould = 40063;

        static int[] CmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCmfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo CmfFixesMethod(string name)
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

        static object ForceCursorMemo(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sCmfActor = Sim.ActiveActor; sCmfTarget = null; sCmfAfter = null; sCmfProbe = null;
                if (sCmfActor == null || sCmfActor.LotCurrent == null) throw new McpException("cursormemo_force: no active Sim on a lot");
                foreach (GameObject o in sCmfActor.LotCurrent.GetObjects<GameObject>())
                {
                    if (o == null || o is Sim || o.HasBeenDestroyed || !o.InWorld) continue;
                    if (o.Interactions == null || o.Interactions.Count == 0) continue;
                    sCmfTarget = o; break;
                }
                if (sCmfTarget == null) throw new McpException("cursormemo_force: no object with interactions on the active Sim's lot");
                sCmfBase = (int[])CmfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["actor"] = sCmfActor.FullName; r["target"] = sCmfTarget.GetType().Name;
                return r;
            }
            if (op == "undo") { sCmfActor = null; sCmfTarget = null; sCmfAfter = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sCmfTarget == null || sCmfBase == null) throw new McpException("cursormemo_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = CmfFixesMethod("CursorMemoProbe");
                sCmfBase = (int[])CmfCounters().Clone();
                sCmfProbe = m.Invoke(null, new object[] { sCmfTarget.ObjectId.Value }) as string;
                sCmfAfter = (int[])CmfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["probe"] = sCmfProbe;
                return t;
            }
            if (op != "read") throw new McpException("cursormemo_force: op setup|trigger|read|undo");
            if (sCmfAfter == null) throw new McpException("cursormemo_force: run op trigger before read");
            int[] c = sCmfAfter;
            int would = c[kCmfWould] - sCmfBase[kCmfWould], fx = c[kCmfFixed] - sCmfBase[kCmfFixed] + c[kCmfHh] - sCmfBase[kCmfHh], err = c[kCmfErr] - sCmfBase[kCmfErr];
            bool? on = ModOn("cursormemo");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fx == 0 ? "BROKEN" : fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "cursormemo force (switch " + (on == true ? "on" : "off") + "): " + sCmfActor.FullName + " hovering " + sCmfTarget.GetType().Name + ", " + sCmfProbe
                + "; repeat cursor checks run again " + would + ", answered from the memo " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_40063"] = would; res["fixed_40060_40061"] = fx; res["errors_40062"] = err;
            return res;
        }
    }
}
