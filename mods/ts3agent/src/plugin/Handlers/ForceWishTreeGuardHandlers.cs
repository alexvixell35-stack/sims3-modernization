using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // wishtreeguard_force (repro wishtreeguard-force, docs/2905): a wish tree whose root node did not parse (its primitive missing)
    // has Root == null; EA's DreamTree.ActivateTreeForSim then throws. The handler builds that tree with EA's public DreamTree
    // constructor (base game, human species, no nodes: exactly what ParseDreamTreeByKey leaves when the root's ParseNodeInstance
    // returns null) and calls EA's ActivateTreeForSim for the active Sim. The tree is never added to EA's tree table.
    //   {op: "trigger"}  line "wishtreeguard force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG".
    //                    BROKEN = EA threw (would 30521 up); FIXED = an empty list came back (fixed 30520 up).
    public static partial class Handlers
    {
        static void RegisterForceWishTreeGuard() { Dispatcher.Register("wishtreeguard_force", ForceWishTreeGuard); }

        static object ForceWishTreeGuard(Args a)
        {
            RequireLive();
            if (a.Str("op", "trigger") != "trigger") throw new McpException("wishtreeguard_force: op trigger");
            Sim me = Util.ActiveSim();
            if (me == null) throw new McpException("wishtreeguard_force: no active Sim");
            int[] live = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (live == null || live.Length <= 30522) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            DreamTree t = new DreamTree(0x7EA5F1C3D2B10001UL, "wishtreeguard repro: root not parsed", 0u, ProductVersion.BaseGame, CASAGSAvailabilityFlags.HumanAgeMask, false);
            if (t.Root != null) throw new McpException("wishtreeguard_force: the synthetic tree has a root");
            int[] b = (int[])live.Clone();
            string call;
            bool empty = false;
            try
            {
                List<ActiveNodeBase> r = t.ActivateTreeForSim(me);
                empty = r != null && r.Count == 0;
                call = "returned " + (r == null ? "null" : r.Count + " nodes");
            }
            catch (Exception e) { call = "threw " + e.GetType().Name; }
            int[] c = (int[])live.Clone();
            int would = c[30521] - b[30521], fix = c[30520] - b[30520], err = c[30522] - b[30522];
            bool? on = ModOn("wishtreeguard");
            string verdict = err > 0 ? "NOBUG" : would > 0 && fix == 0 && !empty ? "BROKEN" : fix > 0 && would == 0 && empty ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "wishtreeguard force (switch " + (on == true ? "on" : "off") + "): rootless tree, EA's ActivateTreeForSim for " + me.FullName + " " + call
                + "; would " + would + ", fixed " + fix + ", errors " + err + "; verdict: " + verdict;
            return res;
        }
    }
}
