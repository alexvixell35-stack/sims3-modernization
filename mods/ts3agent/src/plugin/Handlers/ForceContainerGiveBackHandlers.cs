using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // containergiveback_force (repro containergiveback-force, docs/2185): a buy-mode sell or delete of a bought treasure chest
    // destroys what is stored in it (InventoryComponent.Dispose > Inventory.Dispose > DestroyItems).
    //   {op: "setup"}   creates a treasure chest without a treasure key (EA's class on the scrap model: buy mode's catalogue has no chest)
    //                   owned by the active household's home lot, kept out of the world, and stores two toy boats in it.
    //                   With {of: "sandbox"} a catalogue sandbox takes the chest's place (repro containergiveback-sandbox-force):
    //                   the toys go in with the call EA's "Bury" ends with, a child's digging is not played.
    //   {op: "trigger"} the buy-mode delete: EA's Destroy on the chest with LotManager.sIsBuildBuyModeOn set
    //                   until read or undo (the flag EA's own five give-back containers test; the disposal comes a moment later).
    //   {op: "read"}    line "containergiveback force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = would counter up, both toys destroyed, family inventory unchanged;
    //                   FIXED = fixed counter up and both toys in the active household's family inventory.
    //   {op: "undo"}    takes the toys out of the family inventory again and destroys what is left.
    public static partial class Handlers
    {
        static void RegisterForceContainerGiveBack() { Dispatcher.Register("containergiveback_force", ForceContainerGiveBack); }

        static GameObject sCgfwChest;
        static List<IGameObject> sCgfwToys = new List<IGameObject>();
        static int[] sCgfwBase;
        static int sCgfwFamBefore = -1;
        static bool sCgfwTriggered;
        const int kCgfwWould = 28824, kCgfwFixed = 28825, kCgfwItems = 28826, kCgfwErr = 28827, kCgfwToys = 2;

        static int[] CgfwCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCgfwErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sims3.Gameplay.Inventory CgfwFamily()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || h.SharedFamilyInventory == null || h.SharedFamilyInventory.Inventory == null)
                throw new McpException("containergiveback_force: needs an active household with a home lot and a family inventory");
            return h.SharedFamilyInventory.Inventory;
        }

        static GameObject CgfwMake<T>(string word) where T : GameObject
        {
            string pk;
            if (sProductOfType.TryGetValue(typeof(T).Name.ToLowerInvariant(), out pk))
                foreach (BuildBuyProduct p in Catalog())
                    if (KeyString(p.ProductResourceKey) == pk) return GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
            List<BuildBuyProduct> first = new List<BuildBuyProduct>(), rest = new List<BuildBuyProduct>();
            foreach (BuildBuyProduct p in Catalog())
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf(word) >= 0 || (p.CatalogName ?? "").ToLowerInvariant().IndexOf(word) >= 0) first.Add(p); else rest.Add(p);
            first.AddRange(rest);
            int tries = 0;
            foreach (BuildBuyProduct p in first)
            {
                if (++tries > 800) break;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                if (g is T) { sProductOfType[typeof(T).Name.ToLowerInvariant()] = KeyString(p.ProductResourceKey); return g; }
                try { g.Destroy(); } catch (Exception) { }
            }
            throw new McpException("containergiveback_force: no catalogue product makes a " + typeof(T).Name + " (its pack not installed?)");
        }

        // The model does not matter: the test only sells the chest, nobody opens it.
        static GameObject CgfwChestMake()
        {
            GameObject g = GlobalFunctions.CreateObjectOutOfWorld("scrapPile", ProductVersion.EP2, typeof(TreasureChestEgypt).FullName, null) as GameObject;
            if (g is TreasureChest)
            {
                if (g.Inventory == null) g.AddComponent<Sims3.Gameplay.ObjectComponents.InventoryComponent>(new object[] { false });
                return g;
            }
            string got = g == null ? "nothing" : g.GetType().Name;
            if (g != null) g.Destroy();
            throw new McpException("containergiveback_force: the game made " + got + " for the treasure chest's class");
        }

        static bool? sCgfwMode;  // EA's flag as it was before the trigger
        static void CgfwModeBack() { if (sCgfwMode.HasValue) LotManager.sIsBuildBuyModeOn = sCgfwMode.Value; sCgfwMode = null; }

        static object ForceContainerGiveBack(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sCgfwChest != null || sCgfwToys.Count > 0; CgfwUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                CgfwUndo();
                CgfwFamily();
                try
                {
                    sCgfwChest = a.Str("of", "chest") == "sandbox" ? CgfwMake<Sandbox>("sandbox") : CgfwChestMake();
                    if (sCgfwChest.Inventory == null) throw new McpException("containergiveback_force: the " + sCgfwChest.GetType().Name + " has no inventory");
                    sCgfwChest.SetOwnerLot(Household.ActiveHousehold.LotHome);
                    for (int i = 0; i < kCgfwToys; i++)
                    {
                        IGameObject toy = GlobalFunctions.CreateObjectOutOfWorld("ToyBoat");
                        if (toy == null) continue;
                        if (sCgfwChest.Inventory.TryToAdd(toy)) sCgfwToys.Add(toy); else toy.Destroy();
                    }
                    if (sCgfwToys.Count != kCgfwToys) throw new McpException("containergiveback_force: only " + sCgfwToys.Count + " of " + kCgfwToys + " toy boats went into the " + sCgfwChest.GetType().Name);
                }
                catch (Exception) { CgfwUndo(); throw; }
                sCgfwBase = null; sCgfwTriggered = false;
                Dictionary<string, object> r = Util.Obj();
                r["chest"] = sCgfwChest.GetType().Name; r["stored"] = sCgfwChest.Inventory.NumItemsStored;
                return r;
            }
            if (sCgfwChest == null) throw new McpException("containergiveback_force: run op setup first");
            if (op == "trigger")
            {
                if (sCgfwTriggered) throw new McpException("containergiveback_force: already triggered, run op setup again");
                sCgfwFamBefore = CgfwFamily().NumItemsStored;
                sCgfwBase = (int[])CgfwCounters().Clone();
                // The game disposes of a destroyed object a moment later, in buy mode still inside buy mode: the flag stays up until read or undo.
                sCgfwMode = LotManager.sIsBuildBuyModeOn;
                LotManager.sIsBuildBuyModeOn = true;
                sCgfwChest.Destroy();
                sCgfwTriggered = true;
                Dictionary<string, object> t = Util.Obj();
                t["family_items"] = CgfwFamily().NumItemsStored;
                return t;
            }
            if (op != "read") throw new McpException("containergiveback_force: op setup|trigger|read|undo");
            CgfwModeBack();
            if (!sCgfwTriggered || sCgfwBase == null) throw new McpException("containergiveback_force: run op trigger before read");
            int[] c = CgfwCounters();
            int would = c[kCgfwWould] - sCgfwBase[kCgfwWould], fix = c[kCgfwFixed] - sCgfwBase[kCgfwFixed], items = c[kCgfwItems] - sCgfwBase[kCgfwItems], err = c[kCgfwErr] - sCgfwBase[kCgfwErr];
            Sims3.Gameplay.Inventory fam = CgfwFamily();
            int inFamily = 0, destroyed = 0;
            foreach (IGameObject toy in sCgfwToys) { if (toy.HasBeenDestroyed) destroyed++; else if (fam.Contains(toy)) inFamily++; }
            int arrived = fam.NumItemsStored - sCgfwFamBefore;
            bool? on = ModOn("containergiveback");
            string verdict = err > 0 ? "NOBUG"
                : would > 0 && fix == 0 && inFamily == 0 && destroyed == kCgfwToys ? "BROKEN"
                : fix > 0 && would == 0 && inFamily == kCgfwToys && items == kCgfwToys ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "containergiveback force (switch " + (on == true ? "on" : "off") + "): SIMULATED buy-mode delete of a " + sCgfwChest.GetType().Name + " holding " + kCgfwToys
                + " toys; toys destroyed " + destroyed + ", in the family inventory " + inFamily + " (family inventory " + sCgfwFamBefore + " -> " + (sCgfwFamBefore + arrived)
                + "); would " + would + ", given back " + fix + ", items " + items + ", errors " + err + "; verdict: " + verdict;
            res["would_28824"] = would; res["fixed_28825"] = fix; res["items_28826"] = items; res["errors_28827"] = err;
            return res;
        }

        static void CgfwUndo()
        {
            GameObject chest = sCgfwChest;
            List<IGameObject> toys = new List<IGameObject>(sCgfwToys);
            CgfwModeBack();
            sCgfwChest = null; sCgfwToys.Clear(); sCgfwTriggered = false; sCgfwBase = null;
            Sims3.Gameplay.Inventory fam = null;
            try { fam = CgfwFamily(); } catch (Exception) { }
            foreach (IGameObject toy in toys)
            {
                try
                {
                    if (toy == null || toy.HasBeenDestroyed) continue;
                    if (fam != null && fam.Contains(toy)) fam.TryToRemove(toy);
                    toy.Destroy();
                }
                catch (Exception) { }
            }
            try { if (chest != null && !chest.HasBeenDestroyed) chest.Destroy(); } catch (Exception) { }
        }
    }
}
