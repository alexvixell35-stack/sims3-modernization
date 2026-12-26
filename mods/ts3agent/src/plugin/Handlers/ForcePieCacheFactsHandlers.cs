using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;

namespace Ts3Agent
{
    // piecachefacts_force (repro piecachefacts-force, docs/4405): every base InteractionDefinition Test of a pie build
    // recomputes the actor's nine autonomy facts (Autonomy.CacheValuesToOptimizeTestFunctions). With the fix, a repeat
    // recompute for the same actor and target lot within one click is skipped.
    //   {op: "setup"}   actor = the active Sim, target = an NPC Sim in the world. Remembers the counters.
    //   {op: "trigger"} Ts3Fixes.Fixes.PieCacheFactsProbe(actor, target): EA's target.GetAllInteractionsForActor(actor) and
    //                   then each pair's Test as PieMenu.TestAndBringUpPieMenu runs it, inside one click scope (what the
    //                   OnPick hook opens), then the nine facts compared with a fresh EA recompute (mismatches count as errors).
    //   {op: "read"}    line "piecachefacts force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = facts recomputed per Test (would up, none skipped); FIXED = repeats skipped
    //                   (fixed up), no mismatches.
    //   {op: "undo"}    clears the remembered state (setup changes nothing).
    public static partial class Handlers
    {
        static void RegisterForcePieCacheFacts() { Dispatcher.Register("piecachefacts_force", ForcePieCacheFacts); }

        static Sim sPcffActor, sPcffTarget;
        static int[] sPcffBase, sPcffAfter;
        static string sPcffProbe;
        const int kPcffFixed = 40050, kPcffHh = 40051, kPcffErr = 40052, kPcffWould = 40053;

        static int[] PcffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kPcffWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo PcffFixesMethod(string name)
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

        static object ForcePieCacheFacts(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sPcffActor = Sim.ActiveActor; sPcffTarget = null; sPcffAfter = null; sPcffProbe = null;
                if (sPcffActor == null) throw new McpException("piecachefacts_force: no active Sim");
                foreach (Sim t in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (t == null || t == sPcffActor || t.HasBeenDestroyed || !t.InWorld || t.IsSelectable || t.SimDescription == null || !t.SimDescription.IsHuman) continue;
                    if (sPcffTarget == null || (t.LotCurrent == sPcffActor.LotCurrent && sPcffTarget.LotCurrent != sPcffActor.LotCurrent)) sPcffTarget = t;
                }
                if (sPcffTarget == null) throw new McpException("piecachefacts_force: no NPC Sim in the world");
                sPcffBase = (int[])PcffCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["actor"] = sPcffActor.FullName; r["target"] = sPcffTarget.FullName;
                return r;
            }
            if (op == "undo") { sPcffActor = sPcffTarget = null; sPcffAfter = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sPcffTarget == null || sPcffBase == null) throw new McpException("piecachefacts_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = PcffFixesMethod("PieCacheFactsProbe");
                sPcffBase = (int[])PcffCounters().Clone();
                sPcffProbe = m.Invoke(null, new object[] { sPcffActor, sPcffTarget }) as string;
                sPcffAfter = (int[])PcffCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["probe"] = sPcffProbe;
                return t;
            }
            if (op != "read") throw new McpException("piecachefacts_force: op setup|trigger|read|undo");
            if (sPcffAfter == null) throw new McpException("piecachefacts_force: run op trigger before read");
            int[] c = sPcffAfter;
            int would = c[kPcffWould] - sPcffBase[kPcffWould], fx = c[kPcffFixed] - sPcffBase[kPcffFixed] + c[kPcffHh] - sPcffBase[kPcffHh], err = c[kPcffErr] - sPcffBase[kPcffErr];
            bool? on = ModOn("piecachefacts");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fx == 0 ? "BROKEN" : fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "piecachefacts force (switch " + (on == true ? "on" : "off") + "): " + sPcffActor.FullName + " -> " + sPcffTarget.FullName + ", " + sPcffProbe
                + "; repeat recomputes " + would + ", skipped " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_40053"] = would; res["fixed_40050_40051"] = fx; res["errors_40052"] = err;
            return res;
        }
    }
}
