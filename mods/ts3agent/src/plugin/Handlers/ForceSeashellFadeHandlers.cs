using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // seashellfade_force (repro seashellfade-force, docs/2154): Seashell.CollectSeaShellCommon fades the shell out before
    // Inventory.TryToAdd and puts the opacity back only when the add worked, so a refused pick-up leaves an invisible shell.
    //   {op: "setup"}   the active Sim, a Conch made by EA's Seashell.Make 1.5 m in front of it, and for the repro only the
    //                   Sim's inventory capped at its current item count (Inventory.mMaxInventoryCapacity, put back by undo),
    //                   so EA's TryToAdd refuses the shell (CanAdd: no space left).
    //   {op: "trigger"} the counters taken, EA's CollectSeaShellCommon(sim, shell) called once (the hooked body), the counters
    //                   taken again.
    //   {op: "read"}    line "seashellfade force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the call's deltas.
    //                   BROKEN = EA's false and would 28665 up (shell left at opacity 0); FIXED = EA's false and fixed 28664 up.
    //   {op: "undo"}    the inventory cap back, the shell destroyed.
    public static partial class Handlers
    {
        const int kSfdFixed = 28664, kSfdWould = 28665, kSfdErr = 28666;
        static Sim sSfdSim;
        static Seashell sSfdShell;
        static int sSfdCap = -1;
        static bool sSfdResult;
        static int[] sSfdBase, sSfdAfter;
        static string sSfdFacts;

        static void RegisterForceSeashellFade() { Dispatcher.Register("seashellfade_force", ForceSeashellFade); }

        static int[] SfdCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kSfdErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or a package without SeashellFade.cs counters)");
            return c;
        }

        static object ForceSeashellFade(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo")
            {
                Dictionary<string, object> u = Util.Obj();
                if (sSfdSim != null && !sSfdSim.HasBeenDestroyed && sSfdSim.Inventory != null && sSfdCap >= 0) { sSfdSim.Inventory.mMaxInventoryCapacity = sSfdCap; u["cap_restored"] = sSfdCap; }
                sSfdCap = -1;
                if (sSfdShell != null && !sSfdShell.HasBeenDestroyed)
                {
                    if (sSfdSim != null && sSfdSim.Inventory != null && sSfdSim.Inventory.Contains(sSfdShell)) sSfdSim.Inventory.TryToRemove(sSfdShell);
                    sSfdShell.Destroy(); u["shell_destroyed"] = true;
                }
                sSfdShell = null; sSfdAfter = null;
                return u;
            }
            if (op == "setup")
            {
                Sim sim = Util.ActiveSim();
                if (sim == null || sim.HasBeenDestroyed || sim.Inventory == null) throw new McpException("seashellfade_force: no active Sim");
                Seashell shell = Seashell.Make(SeashellTypes.Conch) as Seashell;
                if (shell == null) throw new McpException("seashellfade_force: Seashell.Make(Conch) made no shell (Island Paradise data missing?)");
                Vector3 p = sim.Position + sim.ForwardVector * 1.5f;
                shell.SetPosition(p);
                sSfdSim = sim; sSfdShell = shell; sSfdBase = null; sSfdAfter = null;
                if (sSfdCap < 0) sSfdCap = sim.Inventory.mMaxInventoryCapacity;
                sim.Inventory.mMaxInventoryCapacity = sim.Inventory.NumItemsStored > 0 ? sim.Inventory.NumItemsStored : -1;  // repro only: no space left (0 would mean no cap)
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["items"] = sim.Inventory.NumItemsStored; r0["cap"] = sim.Inventory.mMaxInventoryCapacity;
                r0["can_add"] = sim.Inventory.CanAdd(shell);
                return r0;
            }
            if (sSfdSim == null || sSfdShell == null || sSfdShell.HasBeenDestroyed) throw new McpException("seashellfade_force: run op setup first");
            if (op == "trigger")
            {
                bool canAdd = sSfdSim.Inventory.CanAdd(sSfdShell);
                sSfdBase = (int[])SfdCounters().Clone();
                sSfdResult = Seashell.CollectSeaShellCommon(sSfdSim, sSfdShell);
                sSfdAfter = (int[])SfdCounters().Clone();
                sSfdFacts = "Conch, inventory can add " + canAdd + ", EA returned " + sSfdResult + ", shell in world " + (sSfdShell.InWorld);
                Dictionary<string, object> tr = Util.Obj();
                tr["facts"] = sSfdFacts; tr["result"] = sSfdResult;
                return tr;
            }
            if (op != "read") throw new McpException("seashellfade_force: op setup|trigger|read|undo");
            if (sSfdAfter == null) throw new McpException("seashellfade_force: run op trigger before read");
            int would = sSfdAfter[kSfdWould] - sSfdBase[kSfdWould], fixd = sSfdAfter[kSfdFixed] - sSfdBase[kSfdFixed], err = sSfdAfter[kSfdErr] - sSfdBase[kSfdErr];
            bool? on = ModOn("seashellfade");
            string verdict = err > 0 || sSfdResult ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "seashellfade force (switch " + (on == true ? "on" : "off") + "): " + sSfdSim.FullName + ", " + sSfdFacts
                + "; left faded " + would + ", fix un-faded " + fixd + ", errors " + err + "; verdict: " + verdict;
            res["would_" + kSfdWould] = would; res["fixed_" + kSfdFixed] = fixd; res["errors_" + kSfdErr] = err;
            return res;
        }
    }
}
