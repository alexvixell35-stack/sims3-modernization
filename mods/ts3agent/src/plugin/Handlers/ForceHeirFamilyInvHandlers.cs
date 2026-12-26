using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Agent
{
    // heirfamilyinv_force (repro heirfamilyinv-force, docs/2183): EA's Sim.MoveInventoryItemsToAFamilyMember picks the heir from
    // Household.Sims (members in the world only); with none it does nothing and the items go with the Sim.
    //   {op: "setup"}   makes a throwaway household of two young adults with EA's SimCreationSpec, puts only the first in the world
    //                   next to the active Sim and gives it three toy boats (EA's CreateObjectOutOfWorld + Inventory.TryToAdd).
    //                   No real household and no real Sim is touched; nobody dies.
    //   {op: "trigger"} EA's own MoveInventoryItemsToAFamilyMember on that Sim (the call the Grim Reaper makes). The counters are
    //                   taken right before this synchronous call, so "read" shows only its deltas.
    //   {op: "read"}    line "heirfamilyinv force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the deltas.
    //                   BROKEN = would counter up, the items still with the Sim, the family inventory unchanged;
    //                   FIXED = fixed counter up, the Sim's inventory empty and every item EA would hand on in the family
    //                   inventory. EA's own order destroys INotTransferableOnDeath items first (the Sim's cell phone and the
    //                   other IHiddenInInventory items a new Sim gets), so those are counted before the call and not expected
    //                   to arrive (first run: 8 items, the phone destroyed, 7 arrived).
    //   {op: "undo"}    destroys the items, the Sim, both descriptions and the household.
    public static partial class Handlers
    {
        static void RegisterForceHeirFamilyInv() { Dispatcher.Register("heirfamilyinv_force", ForceHeirFamilyInv); }

        static Household sHffHouse;
        static List<SimDescription> sHffDescs = new List<SimDescription>();
        static Sim sHffSim;
        static int[] sHffBase, sHffAfter;
        static int sHffSimBefore, sHffSimAfter, sHffFamBefore, sHffFamAfter, sHffNoTransfer;
        const int kHffWould = 28816, kHffFixed = 28817, kHffItems = 28818, kHffErr = 28819, kHffToys = 3;

        static int[] HffCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kHffErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static int HffFam() { return sHffHouse.SharedFamilyInventory != null && sHffHouse.SharedFamilyInventory.Inventory != null ? sHffHouse.SharedFamilyInventory.Inventory.NumItemsStored : -1; }

        static object ForceHeirFamilyInv(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sHffHouse != null; HffUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                HffUndo();
                Sim me = Sim.ActiveActor;
                if (me == null) throw new McpException("heirfamilyinv_force: no active Sim to stand next to");
                try
                {
                    sHffHouse = Household.Create();
                    sHffHouse.SetName("HeirFamilyInvRepro");
                    for (int i = 0; i < 2; i++)
                    {
                        SimUtils.SimCreationSpec spec = new SimUtils.SimCreationSpec();
                        spec.Age = CASAgeGenderFlags.YoungAdult;
                        spec.Normalize();
                        SimDescription sd = spec.Instantiate();
                        sHffHouse.Add(sd);
                        sHffDescs.Add(sd);
                    }
                    Vector3 p = me.Position;
                    p.x += 2f;
                    sHffSim = sHffDescs[0].Instantiate(p);
                    if (sHffSim == null || sHffSim.Inventory == null) throw new McpException("heirfamilyinv_force: the game did not put the test Sim in the world");
                    int added = 0;
                    for (int i = 0; i < kHffToys; i++)
                    {
                        IGameObject toy = GlobalFunctions.CreateObjectOutOfWorld("ToyBoat");
                        if (toy == null) continue;
                        if (sHffSim.Inventory.TryToAdd(toy)) added++; else toy.Destroy();
                    }
                    if (added != kHffToys) throw new McpException("heirfamilyinv_force: only " + added + " of " + kHffToys + " toy boats went into the test Sim's inventory");
                }
                catch (Exception) { HffUndo(); throw; }
                sHffBase = null; sHffAfter = null;
                Dictionary<string, object> r = Util.Obj();
                r["sim"] = sHffSim.FullName; r["members"] = sHffHouse.SimDescriptions.Count; r["members_in_world"] = sHffHouse.Sims.Count;
                r["items"] = sHffSim.Inventory.NumItemsStored;
                return r;
            }
            if (sHffHouse == null || sHffSim == null) throw new McpException("heirfamilyinv_force: run op setup first");
            if (op == "trigger")
            {
                if (sHffSim.HasBeenDestroyed) throw new McpException("heirfamilyinv_force: the test Sim is gone, run op setup again");
                if (sHffHouse.Sims.Count != 1 || sHffHouse.SimDescriptions.Count != 2) throw new McpException("heirfamilyinv_force: the test household must have 2 members with 1 in the world, has "
                    + sHffHouse.SimDescriptions.Count + " / " + sHffHouse.Sims.Count);
                if (HffFam() < 0) throw new McpException("heirfamilyinv_force: the test household has no family inventory yet");
                sHffSimBefore = sHffSim.Inventory.NumItemsStored; sHffFamBefore = HffFam();
                sHffNoTransfer = sHffSim.Inventory.FindAll<INotTransferableOnDeath>(false).Count; // EA destroys these first, heir or not
                sHffBase = (int[])HffCounters().Clone(); // deltas of this one synchronous call only
                sHffSim.MoveInventoryItemsToAFamilyMember();
                sHffAfter = (int[])HffCounters().Clone();
                sHffSimAfter = sHffSim.Inventory.NumItemsStored; sHffFamAfter = HffFam();
                Dictionary<string, object> t = Util.Obj();
                t["sim_items"] = sHffSimAfter; t["family_items"] = sHffFamAfter; t["not_transferable"] = sHffNoTransfer;
                return t;
            }
            if (op != "read") throw new McpException("heirfamilyinv_force: op setup|trigger|read|undo");
            if (sHffAfter == null) throw new McpException("heirfamilyinv_force: run op trigger before read");
            int would = sHffAfter[kHffWould] - sHffBase[kHffWould], fix = sHffAfter[kHffFixed] - sHffBase[kHffFixed],
                items = sHffAfter[kHffItems] - sHffBase[kHffItems], err = sHffAfter[kHffErr] - sHffBase[kHffErr];
            int arrived = sHffFamAfter - sHffFamBefore, handOn = sHffSimBefore - sHffNoTransfer;
            bool? on = ModOn("heirfamilyinv");
            string verdict = err > 0 ? "NOBUG"
                : would > 0 && fix == 0 && arrived == 0 && sHffSimAfter == sHffSimBefore ? "BROKEN"
                : fix > 0 && would == 0 && arrived == handOn && arrived >= kHffToys && sHffSimAfter == 0 && items == arrived ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "heirfamilyinv force (switch " + (on == true ? "on" : "off") + "): " + sHffSim.FullName + ", 2 members, 1 in the world; Sim items "
                 + sHffSimBefore + " -> " + sHffSimAfter + " (" + sHffNoTransfer + " not transferable on death, destroyed by EA's rule), family inventory " + sHffFamBefore + " -> " + sHffFamAfter + "; would " + would + ", moved " + fix
                + ", items " + items + ", errors " + err + "; verdict: " + verdict;
            res["would_28816"] = would; res["fixed_28817"] = fix; res["items_28818"] = items; res["errors_28819"] = err;
            return res;
        }

        static void HffUndo()
        {
            Household h = sHffHouse;
            sHffHouse = null; sHffSim = null;
            List<SimDescription> descs = new List<SimDescription>(sHffDescs);
            sHffDescs.Clear();
            if (h == null) return;
            try { if (h.SharedFamilyInventory != null && h.SharedFamilyInventory.Inventory != null) h.SharedFamilyInventory.Inventory.DestroyItems(); } catch (Exception) { }
            foreach (SimDescription sd in descs)
            {
                try
                {
                    Sim s = sd.CreatedSim;
                    if (s != null && !s.HasBeenDestroyed) { if (s.Inventory != null) s.Inventory.DestroyItems(); }
                    if (sd.Household != null) sd.Household.Remove(sd);
                    sd.Dispose(true, false, true);
                }
                catch (Exception) { }
            }
            try { h.Dispose(); } catch (Exception) { }
        }
    }
}
