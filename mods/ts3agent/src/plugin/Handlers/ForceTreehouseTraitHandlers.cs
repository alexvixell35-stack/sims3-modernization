using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;

namespace Ts3Agent
{
    // treehousetrait_force (repro treehousetrait-force, docs/5004): a treehouse Try for Baby conception sets the treehouse's
    // baby trait only when a parent is the selected Sim (EA's OnWooHooFinished gates SetForcedBabyTrait on it).
    // The harness saves have no treehouse, so the step drives the part after EA's roll: EA's Pregnancy.Start on an NPC couple
    // (neither selected, so EA's OnWooHooFinished sets no trait), then ts3fixes' after-step (Fixes.TreehouseTraitAfterStart,
    // the code the OnWooHooFinished hook runs) with TreehouseCastle's trait list.
    //   {op: "setup"}   picks an NPC young adult or adult woman (not pregnant) and man, neither selectable.
    //   {op: "trigger"} EA's Pregnancy.Start, then the after-step.
    //   {op: "read"}    line "treehousetrait force (switch off|on): ...; verdict: BROKEN|FIXED|NOCASE". BROKEN = no forced
    //                   trait and would up; FIXED = a Castle trait forced, fixed up.
    //   {op: "undo"}    clears the pregnancy.
    public static partial class Handlers
    {
        static void RegisterForceTreehouseTrait() { Dispatcher.Register("treehousetrait_force", ForceTreehouseTrait); }

        const int kTtfFixed = 43640, kTtfWould = 43641, kTtfErr = 43642;
        static Sim sTtfMom, sTtfDad;
        static int[] sTtfBase;
        static string sTtfAfter = "not run";

        static int[] TtfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kTtfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static bool TtfNpc(Sim s, bool female)
        {
            return s != null && !s.HasBeenDestroyed && s.InWorld && !s.IsSelectable && s.SimDescription != null && s.SimDescription.IsHuman
                && s.SimDescription.IsFemale == female && (s.SimDescription.YoungAdult || s.SimDescription.Adult) && s.Household != null
                && s.Household != Household.ActiveHousehold && s.BuffManager != null;
        }

        static object ForceTreehouseTrait(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "setup")
            {
                TtfUndo();
                sTtfMom = sTtfDad = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (sTtfMom == null && TtfNpc(s, true) && !s.SimDescription.IsPregnant) sTtfMom = s;
                    else if (sTtfDad == null && TtfNpc(s, false) && !s.SimDescription.IsPregnant) sTtfDad = s;
                }
                if (sTtfMom == null || sTtfDad == null) throw new McpException("treehousetrait_force: need an NPC young adult or adult woman and man");
                sTtfBase = (int[])TtfCounters().Clone();
                sTtfAfter = "not run";
                Dictionary<string, object> r = Util.Obj(); r["mom"] = sTtfMom.FullName; r["dad"] = sTtfDad.FullName; return r;
            }
            if (op == "undo") { bool had = TtfUndo(); Dictionary<string, object> u = Util.Obj(); u["cleared"] = had; return u; }
            if (sTtfMom == null || sTtfBase == null) throw new McpException("treehousetrait_force: run op setup first");
            if (op == "trigger")
            {
                if (!Pregnancy.Start(sTtfMom, sTtfDad) || sTtfMom.SimDescription.Pregnancy == null) throw new McpException("treehousetrait_force: EA's Pregnancy.Start refused");
                MethodInfo m = null;
                foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type t = asm.GetType("Ts3Fixes.Fixes", false);
                    m = t != null ? t.GetMethod("TreehouseTraitAfterStart", BindingFlags.Public | BindingFlags.Static) : null;
                    if (m != null) break;
                }
                if (m == null) throw new McpException("treehousetrait_force: Fixes.TreehouseTraitAfterStart not found (older ts3fixes)");
                sTtfAfter = m.Invoke(null, new object[] { sTtfMom, sTtfDad, null }) as string;
                Dictionary<string, object> t2 = Util.Obj(); t2["after"] = sTtfAfter; return t2;
            }
            if (op != "read") throw new McpException("treehousetrait_force: op setup|trigger|read|undo");
            int[] c = TtfCounters();
            int would = c[kTtfWould] - sTtfBase[kTtfWould], fixd = c[kTtfFixed] - sTtfBase[kTtfFixed], err = c[kTtfErr] - sTtfBase[kTtfErr];
            Pregnancy p = sTtfMom.SimDescription.Pregnancy;
            bool forced = p != null && p.ForcedTrait != TraitNames.Unknown;
            bool? on = ModOn("treehousetrait");
            string verdict = err > 0 || p == null ? "NOCASE" : !forced && would >= 1 && fixd == 0 ? "BROKEN" : forced && fixd >= 1 && would == 0 ? "FIXED" : "NOCASE";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "treehousetrait force (switch " + (on == true ? "on" : "off") + "): " + sTtfMom.FullName + "; after-step " + sTtfAfter + "; forced trait "
                + (p != null ? p.ForcedTrait.ToString() : "none") + "; unset seen " + would + ", set " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_43641"] = would; res["fixed_43640"] = fixd; res["errors_43642"] = err;
            return res;
        }

        static bool TtfUndo()
        {
            if (sTtfMom == null || sTtfMom.HasBeenDestroyed || sTtfMom.SimDescription == null) return false;
            bool had = sTtfMom.SimDescription.Pregnancy != null;
            if (had) sTtfMom.SimDescription.ClearPregnancyData();
            if (sTtfMom.BuffManager != null) sTtfMom.BuffManager.RemoveElement(BuffNames.Pregnant);
            return had;
        }
    }
}
