using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // containergiveback_force (repro containergiveback-force, docs/2185): a buy-mode sell or delete of a bought treasure chest
    // destroys what is stored in it (InventoryComponent.Dispose > Inventory.Dispose > DestroyItems).
    //   {op: "setup"}   creates a catalogue treasure chest (the first product that makes a TreasureChest, no treasure key) owned
    //                   by the active household's home lot, kept out of the world, and stores two toy boats in it.
    //   {op: "trigger"} the buy-mode delete: EA's Destroy on the chest with LotManager.sIsBuildBuyModeOn set for that one
    //                   synchronous call (the flag EA's own five give-back containers test), then put back.
    //   {op: "read"}    line "containergiveback force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" + the counter deltas.
    //                   BROKEN = would counter up, both toys destroyed, family inventory unchanged;
    //                   FIXED = fixed counter up and both toys in the active household's family inventory.
    //   {op: "undo"}    takes the toys out of the family inventory again and destroys what is left.
    public static partial class Handlers
    {
        static void RegisterForceContainerGiveBack() { Dispatcher.Register("containergiveback_force", ForceContainerGiveBack); }

        static GameObject sCgfChest;
        static List<IGameObject> sCgfToys = new List<IGameObject>();
        static int[] sCgfBase;
        static int sCgfFamBefore = -1;
        static bool sCgfTriggered;
        const int kCgfWould = 28824, kCgfFixed = 28825, kCgfItems = 28826, kCgfErr = 28827, kCgfToys = 2;

        static int[] CgfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kCgfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static Sims3.Gameplay.Inventory CgfFamily()
        {
            Household h = Household.ActiveHousehold;
            if (h == null || h.LotHome == null || h.SharedFamilyInventory == null || h.SharedFamilyInventory.Inventory == null)
                throw new McpException("containergiveback_force: needs an active household with a home lot and a family inventory");
            return h.SharedFamilyInventory.Inventory;
        }

        static GameObject CgfMakeChest()
        {
            string pk;
            if (sProductOfType.TryGetValue("treasurechest", out pk))
                foreach (BuildBuyProduct p in Catalog())
                    if (KeyString(p.ProductResourceKey) == pk) return GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject;
            List<BuildBuyProduct> first = new List<BuildBuyProduct>(), rest = new List<BuildBuyProduct>();
            foreach (BuildBuyProduct p in Catalog())
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("chest") >= 0 || (p.CatalogName ?? "").ToLowerInvariant().IndexOf("chest") >= 0) first.Add(p); else rest.Add(p);
            first.AddRange(rest);
            int tries = 0;
            foreach (BuildBuyProduct p in first)
            {
                if (++tries > 800) break;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                if (g is TreasureChest) { sProductOfType["treasurechest"] = KeyString(p.ProductResourceKey); return g; }
                try { g.Destroy(); } catch (Exception) { }
            }
            throw new McpException("containergiveback_force: no catalogue product makes a TreasureChest (World Adventures not installed?)");
        }

        static object ForceContainerGiveBack(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sCgfChest != null || sCgfToys.Count > 0; CgfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                CgfUndo();
                CgfFamily();
                try
                {
                    sCgfChest = CgfMakeChest();
                    if (sCgfChest.Inventory == null) throw new McpException("containergiveback_force: the chest has no inventory");
                    sCgfChest.SetOwnerLot(Household.ActiveHousehold.LotHome);
                    for (int i = 0; i < kCgfToys; i++)
                    {
                        IGameObject toy = GlobalFunctions.CreateObjectOutOfWorld("ToyBoat");
                        if (toy == null) continue;
                        if (sCgfChest.Inventory.TryToAdd(toy)) sCgfToys.Add(toy); else toy.Destroy();
                    }
                    if (sCgfToys.Count != kCgfToys) throw new McpException("containergiveback_force: only " + sCgfToys.Count + " of " + kCgfToys + " toy boats went into the chest");
                }
                catch (Exception) { CgfUndo(); throw; }
                sCgfBase = null; sCgfTriggered = false;
                Dictionary<string, object> r = Util.Obj();
                r["chest"] = sCgfChest.GetType().Name; r["stored"] = sCgfChest.Inventory.NumItemsStored;
                return r;
            }
            if (sCgfChest == null) throw new McpException("containergiveback_force: run op setup first");
            if (op == "trigger")
            {
                if (sCgfTriggered) throw new McpException("containergiveback_force: already triggered, run op setup again");
                sCgfFamBefore = CgfFamily().NumItemsStored;
                sCgfBase = (int[])CgfCounters().Clone();
                bool was = LotManager.sIsBuildBuyModeOn;
                LotManager.sIsBuildBuyModeOn = true;
                try { sCgfChest.Destroy(); }
                finally { LotManager.sIsBuildBuyModeOn = was; }
                sCgfTriggered = true;
                Dictionary<string, object> t = Util.Obj();
                t["family_items"] = CgfFamily().NumItemsStored;
                return t;
            }
            if (op != "read") throw new McpException("containergiveback_force: op setup|trigger|read|undo");
            if (!sCgfTriggered || sCgfBase == null) throw new McpException("containergiveback_force: run op trigger before read");
            int[] c = CgfCounters();
            int would = c[kCgfWould] - sCgfBase[kCgfWould], fix = c[kCgfFixed] - sCgfBase[kCgfFixed], items = c[kCgfItems] - sCgfBase[kCgfItems], err = c[kCgfErr] - sCgfBase[kCgfErr];
            Sims3.Gameplay.Inventory fam = CgfFamily();
            int inFamily = 0, destroyed = 0;
            foreach (IGameObject toy in sCgfToys) { if (toy.HasBeenDestroyed) destroyed++; else if (fam.Contains(toy)) inFamily++; }
            int arrived = fam.NumItemsStored - sCgfFamBefore;
            bool? on = ModOn("containergiveback");
            string verdict = err > 0 ? "NOBUG"
                : would > 0 && fix == 0 && inFamily == 0 && destroyed == kCgfToys ? "BROKEN"
                : fix > 0 && would == 0 && inFamily == kCgfToys && items == kCgfToys ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "containergiveback force (switch " + (on == true ? "on" : "off") + "): buy-mode delete of a " + sCgfChest.GetType().Name + " holding " + kCgfToys
                + " toys; toys destroyed " + destroyed + ", in the family inventory " + inFamily + " (family inventory " + sCgfFamBefore + " -> " + (sCgfFamBefore + arrived)
                + "); would " + would + ", given back " + fix + ", items " + items + ", errors " + err + "; verdict: " + verdict;
            res["would_28824"] = would; res["fixed_28825"] = fix; res["items_28826"] = items; res["errors_28827"] = err;
            return res;
        }

        static void CgfUndo()
        {
            GameObject chest = sCgfChest;
            List<IGameObject> toys = new List<IGameObject>(sCgfToys);
            sCgfChest = null; sCgfToys.Clear(); sCgfTriggered = false; sCgfBase = null;
            Sims3.Gameplay.Inventory fam = null;
            try { fam = CgfFamily(); } catch (Exception) { }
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
