using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;

namespace Ts3Agent
{
    // socialtestmemo_force (repro socialtestmemo-force, docs/4404): a click on a Sim tests every social twice (AddSocials,
    // then the pie menu). With the memo, the second Test of a pair in the same pie build is answered from the first.
    //   {op: "setup"}   actor = the active Sim, target = an NPC Sim in the world. Remembers the counters.
    //   {op: "trigger"} Ts3Fixes.Fixes.SocialTestMemoProbe(actor, target): EA's target.GetAllInteractionsForActor(actor) and
    //                   then each pair's Test as PieMenu.TestAndBringUpPieMenu runs it, inside one memo scope (what the
    //                   OnPick hook opens), then each social pair tested again outside the scope (mismatches count as errors).
    //   {op: "read"}    line "socialtestmemo force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                   BROKEN = socials tested twice (would up, no memo answers); FIXED = second Tests answered from the memo
    //                   (fixed up), no mismatches.
    //   {op: "undo"}    clears the remembered state (setup changes nothing).
    public static partial class Handlers
    {
        static void RegisterForceSocialTestMemo() { Dispatcher.Register("socialtestmemo_force", ForceSocialTestMemo); }

        static Sim sStmfActor, sStmfTarget;
        static int[] sStmfBase, sStmfAfter;
        static string sStmfProbe;
        const int kStmfFixed = 40040, kStmfHh = 40041, kStmfErr = 40042, kStmfWould = 40043;

        static int[] StmfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kStmfWould) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static MethodInfo StmfFixesMethod(string name)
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

        static object ForceSocialTestMemo(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                sStmfActor = Sim.ActiveActor; sStmfTarget = null; sStmfAfter = null; sStmfProbe = null;
                if (sStmfActor == null) throw new McpException("socialtestmemo_force: no active Sim");
                foreach (Sim t in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (t == null || t == sStmfActor || t.HasBeenDestroyed || !t.InWorld || t.IsSelectable || t.SimDescription == null || !t.SimDescription.IsHuman) continue;
                    if (sStmfTarget == null || (t.LotCurrent == sStmfActor.LotCurrent && sStmfTarget.LotCurrent != sStmfActor.LotCurrent)) sStmfTarget = t;
                }
                if (sStmfTarget == null) throw new McpException("socialtestmemo_force: no NPC Sim in the world");
                sStmfBase = (int[])StmfCounters().Clone();
                Dictionary<string, object> r = Util.Obj();
                r["actor"] = sStmfActor.FullName; r["target"] = sStmfTarget.FullName;
                return r;
            }
            if (op == "undo") { sStmfActor = sStmfTarget = null; sStmfAfter = null; Dictionary<string, object> u = Util.Obj(); u["undone"] = true; return u; }
            if (sStmfTarget == null || sStmfBase == null) throw new McpException("socialtestmemo_force: run op setup first");
            if (op == "trigger")
            {
                MethodInfo m = StmfFixesMethod("SocialTestMemoProbe");
                sStmfBase = (int[])StmfCounters().Clone();
                sStmfProbe = m.Invoke(null, new object[] { sStmfActor, sStmfTarget }) as string;
                sStmfAfter = (int[])StmfCounters().Clone();
                Dictionary<string, object> t = Util.Obj();
                t["probe"] = sStmfProbe;
                return t;
            }
            if (op != "read") throw new McpException("socialtestmemo_force: op setup|trigger|read|undo");
            if (sStmfAfter == null) throw new McpException("socialtestmemo_force: run op trigger before read");
            int[] c = sStmfAfter;
            int would = c[kStmfWould] - sStmfBase[kStmfWould], fx = c[kStmfFixed] - sStmfBase[kStmfFixed] + c[kStmfHh] - sStmfBase[kStmfHh], err = c[kStmfErr] - sStmfBase[kStmfErr];
            bool? on = ModOn("socialtestmemo");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fx == 0 ? "BROKEN" : fx > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "socialtestmemo force (switch " + (on == true ? "on" : "off") + "): " + sStmfActor.FullName + " -> " + sStmfTarget.FullName + ", " + sStmfProbe
                + "; social Tests repeated " + would + ", answered from the memo " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_40043"] = would; res["fixed_40040_40041"] = fx; res["errors_40042"] = err;
            return res;
        }
    }
}
