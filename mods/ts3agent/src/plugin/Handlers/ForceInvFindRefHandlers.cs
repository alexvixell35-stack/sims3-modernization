using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.FoodObjects;

namespace Ts3Agent
{
    // invfindref_force (repro invfindref-force, docs/3703): EA's Inventory.FindItem(IGameObject) looks only in stacks whose top
    // item stacks with the object, so an object left in a stack whose top no longer stacks with it is not found.
    //   {op: "setup"}   a household Sim gets one apple and one tomato (EA's Ingredient.Create + TryToAdd, two stacks); the
    //                   tomato's entry is moved into the apple's stack, the state Identify Seeds leaves (docs/2174).
    //   {op: "trigger"} EA's sim.Inventory.GetStackNumber(tomato) once (it calls FindItem); counters taken around it.
    //   {op: "read"}    "invfindref force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = 0 (not found) and would
    //                   up; FIXED = the apple stack's number and fixed up.
    //   {op: "undo"}    the stacks are put back as they were, both items taken out and destroyed.
    public static partial class Handlers
    {
        static void RegisterForceInvFindRef() { Dispatcher.Register("invfindref_force", ForceInvFindRef); }

        static Sim sIfrSim;
        static Ingredient sIfrApple, sIfrTomato;
        static InventoryStack sIfrTomStack, sIfrAppleStack;
        static InventoryItem sIfrMoved;
        static Ingredient sIfrProbe;  // the one of the two that lies below the top: EA finds the top itself
        static uint sIfrTomKey, sIfrAppleKey, sIfrGot;
        static int[] sIfrBase, sIfrAfter;
        const int kIfrfWould = 35824, kIfrfFixed = 35825, kIfrfErr = 35826;

        static int[] IfrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kIfrfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Ingredient IfrfMake(string name)
        {
            IngredientData d;
            if (!IngredientData.NameToDataMap.TryGetValue(name, out d) || d == null) throw new McpException("invfindref_force: no ingredient data '" + name + "'");
            Ingredient i = Ingredient.Create(d);
            if (i == null) throw new McpException("invfindref_force: Ingredient.Create failed for " + name);
            return i;
        }

        static object ForceInvFindRef(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sIfrSim != null; IfrfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                IfrfUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null && Household.ActiveHousehold != null)
                    foreach (Sim s in Household.ActiveHousehold.Sims) if (s != null && !s.HasBeenDestroyed && s.Inventory != null) { sim = s; break; }
                if (sim == null || sim.Inventory == null || sim.IsNPC) throw new McpException("invfindref_force: no household Sim with an inventory");
                sIfrSim = sim;
                sIfrApple = IfrfMake("Apple"); sIfrTomato = IfrfMake("Tomato");
                if (sIfrApple.StacksWith(sIfrTomato) || sIfrTomato.StacksWith(sIfrApple)) { IfrfUndo(); throw new McpException("invfindref_force: apple and tomato stack together"); }
                if (!sim.Inventory.TryToAdd(sIfrApple) || !sim.Inventory.TryToAdd(sIfrTomato)) { IfrfUndo(); throw new McpException("invfindref_force: the Sim's inventory refused an item"); }
                Dictionary<uint, InventoryStack> items = sim.Inventory.InventoryItems;
                InventoryItem tomItem = null;
                foreach (KeyValuePair<uint, InventoryStack> kv in items)
                    foreach (InventoryItem it in kv.Value.List)
                    {
                        if (it.Object == sIfrApple) { sIfrAppleKey = kv.Key; sIfrAppleStack = kv.Value; }
                        if (it.Object == sIfrTomato) { sIfrTomKey = kv.Key; sIfrTomStack = kv.Value; tomItem = it; }
                    }
                if (sIfrAppleStack == null || sIfrTomStack == null || sIfrAppleStack == sIfrTomStack || sIfrTomStack.List.Count != 1)
                { IfrfUndo(); throw new McpException("invfindref_force: expected two separate stacks"); }
                items.Remove(sIfrTomKey);
                sIfrMoved = new InventoryItem(sIfrTomato, sIfrAppleKey);
                sIfrAppleStack.List.Add(sIfrMoved);  // a sorted list: either of the two can end up on top
                sIfrProbe = sIfrAppleStack.List[0].Object == sIfrTomato ? sIfrApple : sIfrTomato;
                sIfrBase = null; sIfrAfter = null; sIfrGot = 0;
                Dictionary<string, object> r0 = Util.Obj();
                r0["probe"] = sIfrProbe == sIfrApple ? "apple" : "tomato"; r0["apple_stack"] = sIfrAppleKey; r0["tomato_stack_removed"] = sIfrTomKey;
                return r0;
            }
            if (sIfrSim == null || sIfrMoved == null) throw new McpException("invfindref_force: run op setup first");
            if (op == "trigger")
            {
                // last in the apple's stack, whatever the game did with the inventory since the setup
                InventoryStack now = null;
                InventoryItem apple = null;
                List<uint> empty = new List<uint>();
                foreach (KeyValuePair<uint, InventoryStack> kv in sIfrSim.Inventory.InventoryItems)
                {
                    for (int i = kv.Value.List.Count - 1; i >= 0; i--) if (kv.Value.List[i].Object == sIfrTomato) kv.Value.List.RemoveAt(i);
                    foreach (InventoryItem it in kv.Value.List) if (it.Object == sIfrApple) { now = kv.Value; apple = it; sIfrAppleKey = kv.Key; }
                    if (kv.Value.List.Count == 0) empty.Add(kv.Key);
                }
                foreach (uint k in empty) sIfrSim.Inventory.InventoryItems.Remove(k);
                if (now == null) throw new McpException("invfindref_force: the apple is gone");
                sIfrMoved = new InventoryItem(sIfrTomato, sIfrAppleKey);
                now.List.Add(sIfrMoved);  // sorted by quality: the newest of the same quality goes on top
                if (now.List[0].Object == sIfrTomato) { now.List.ReplaceAt(0, apple); now.List.ReplaceAt(1, sIfrMoved); }
                sIfrBase = (int[])IfrfCounters().Clone();
                sIfrGot = sIfrSim.Inventory.GetStackNumber(sIfrProbe);
                sIfrAfter = (int[])IfrfCounters().Clone();
                Dictionary<string, object> tr = Util.Obj();
                tr["stack_number"] = sIfrGot; tr["top"] = now.List[0].Object.GetType().Name; tr["items"] = now.List.Count; tr["stacks_with_top"] = sIfrTomato.StacksWith(now.List[0].Object);
                return tr;
            }
            if (op != "read") throw new McpException("invfindref_force: op setup|trigger|read|undo");
            if (sIfrAfter == null) throw new McpException("invfindref_force: run op trigger before read");
            int would = sIfrAfter[kIfrfWould] - sIfrBase[kIfrfWould], fx = sIfrAfter[kIfrfFixed] - sIfrBase[kIfrfFixed], err = sIfrAfter[kIfrfErr] - sIfrBase[kIfrfErr];
            bool? on = ModOn("invfindref");
            string verdict = err > 0 ? "NOBUG" : sIfrGot == 0 && would > 0 ? "BROKEN" : sIfrGot == sIfrAppleKey && fx > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "invfindref force (switch " + (on == true ? "on" : "off") + "): " + (sIfrProbe == sIfrApple ? "an apple below a tomato" : "a tomato below an apple") + " in stack " + sIfrAppleKey
                + "; GetStackNumber of the lower one = " + sIfrGot + "; would " + would + ", fixed " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_35824"] = would; res["fixed_35825"] = fx; res["errors_35826"] = err;
            return res;
        }

        static void IfrfUndo()
        {
            Sim sim = sIfrSim;
            Inventory inv = sim == null ? null : sim.Inventory;
            if (inv != null && sIfrMoved != null)
            {
                if (sIfrAppleStack != null) sIfrAppleStack.List.Remove(sIfrMoved);
                if (sIfrTomStack != null && !inv.InventoryItems.ContainsKey(sIfrTomKey)) inv.InventoryItems[sIfrTomKey] = sIfrTomStack;
            }
            foreach (Ingredient i in new Ingredient[] { sIfrApple, sIfrTomato })
            {
                if (i == null || i.HasBeenDestroyed) continue;
                if (inv != null) inv.TryToRemove(i);
                i.Destroy();
            }
            sIfrSim = null; sIfrApple = null; sIfrTomato = null; sIfrTomStack = null; sIfrAppleStack = null; sIfrMoved = null; sIfrProbe = null;
            sIfrTomKey = 0; sIfrAppleKey = 0; sIfrGot = 0; sIfrBase = null; sIfrAfter = null;
        }
    }
}
