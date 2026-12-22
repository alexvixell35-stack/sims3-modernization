using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // alchemyreserve_force (repro alchemyreserve-force, docs/3700): EA's Alchemy Station checks each recipe line on its own, so
    // one item can serve two lines; Run then brews with a line missing.
    //   {op: "setup"}   a household Sim; every mushroom in the Sim's and the family inventory is taken out and kept aside; one
    //                   Red Toadstool (EA's Ingredient.Create) goes into the Sim's inventory; an Alchemy Station is made out of
    //                   world (catalogue product whose object is an AlchemyStation; nothing is placed). Undoes an earlier setup.
    //   {op: "trigger"} EA's AlchemyStation.FindAlchemyIngredient for both lines of PotentSleepPotion (Mushroom "Any" + Ingredient
    //                   "Red Toadstools"), in recipe order, as the Mix Potion dialog asks them. Counters right before and after.
    //   {op: "read"}    "alchemyreserve force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG". BROKEN = both lines answered
    //                   with the one toadstool and would went up; FIXED = the mushroom line answers nothing, the named line the
    //                   toadstool, and fixed went up.
    //   {op: "undo"}    the toadstool is destroyed, the station destroyed, the kept mushrooms go back where they were.
    public static partial class Handlers
    {
        static void RegisterForceAlchemyReserve() { Dispatcher.Register("alchemyreserve_force", ForceAlchemyReserve); }

        static Sim sAlrfSim;
        static Ingredient sAlrfToad;
        static AlchemyStation sAlrfStation;
        static List<KeyValuePair<Inventory, IGameObject>> sAlrfKept = new List<KeyValuePair<Inventory, IGameObject>>();
        static int[] sAlrfBase, sAlrfAfter;
        static IGameObject sAlrfL0, sAlrfL1;
        const int kAlrfWould = 35800, kAlrfFixed = 35801, kAlrfErr = 35804;

        static int[] AlrfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= kAlrfErr) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            return c;
        }

        static void AlrfPark(Inventory inv)
        {
            if (inv == null || inv.InventoryItems == null) return;
            List<IGameObject> objs = new List<IGameObject>();
            foreach (InventoryStack s in inv.InventoryItems.Values)
                if (s != null && s.List != null)
                    foreach (InventoryItem it in s.List)
                    {
                        Ingredient ing = it == null ? null : it.Object as Ingredient;
                        if (ing != null && ing.Data != null && (ing.Data.IsMushrooms || ing.IngredientTypeName == "Red Toadstools")) objs.Add(ing);
                    }
            foreach (IGameObject o in objs) if (inv.TryToRemove(o)) sAlrfKept.Add(new KeyValuePair<Inventory, IGameObject>(inv, o));
        }

        static AlchemyStation AlrfStation()
        {
            List<BuildBuyProduct> first = new List<BuildBuyProduct>(), rest = new List<BuildBuyProduct>();
            foreach (BuildBuyProduct p in Catalog())
                (((p.ObjectInstanceName ?? "") + "|" + (p.CatalogName ?? "")).ToLowerInvariant().IndexOf("alchemy") >= 0 ? first : rest).Add(p);
            first.AddRange(rest);
            int tries = 0;
            foreach (BuildBuyProduct p in first)
            {
                if (++tries > 600) break;
                GameObject g = null;
                try { g = Sims3.Gameplay.GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                if (g is AlchemyStation) return (AlchemyStation)g;
                try { g.Destroy(); } catch (Exception) { }
            }
            return null;
        }

        static object ForceAlchemyReserve(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "undo") { bool had = sAlrfSim != null; AlrfUndo(); Dictionary<string, object> u = Util.Obj(); u["undone"] = had; return u; }
            if (op == "setup")
            {
                AlrfUndo();
                Sim sim = Sim.ActiveActor;
                if (sim == null && Household.ActiveHousehold != null)
                    foreach (Sim s in Household.ActiveHousehold.Sims) if (s != null && !s.HasBeenDestroyed && s.Inventory != null) { sim = s; break; }
                if (sim == null || sim.Inventory == null || sim.IsNPC) throw new McpException("alchemyreserve_force: no household Sim with an inventory");
                IngredientData d;
                if (!IngredientData.NameToDataMap.TryGetValue("Red Toadstools", out d) || d == null) throw new McpException("alchemyreserve_force: no ingredient data 'Red Toadstools'");
                if (AlchemyRecipe.GetAlchemyRecipe("PotentSleepPotion") == null) throw new McpException("alchemyreserve_force: no recipe PotentSleepPotion (Supernatural not installed?)");
                sAlrfSim = sim;
                AlrfPark(sim.Inventory);
                if (sim.Household != null && sim.Household.SharedFamilyInventory != null) AlrfPark(sim.Household.SharedFamilyInventory.Inventory);
                sAlrfToad = Ingredient.Create(d);
                if (sAlrfToad == null || !sim.Inventory.TryToAdd(sAlrfToad)) { AlrfUndo(); throw new McpException("alchemyreserve_force: the Red Toadstool could not be made or added"); }
                sAlrfStation = AlrfStation();
                if (sAlrfStation == null) { AlrfUndo(); throw new McpException("alchemyreserve_force: no catalogue product makes an AlchemyStation"); }
                sAlrfBase = null; sAlrfAfter = null;
                Dictionary<string, object> r0 = Util.Obj();
                r0["sim"] = sim.FullName; r0["mushrooms_kept_aside"] = sAlrfKept.Count; r0["is_mushroom"] = d.IsMushrooms;
                return r0;
            }
            if (sAlrfSim == null || sAlrfToad == null || sAlrfStation == null) throw new McpException("alchemyreserve_force: run op setup first");
            if (op == "trigger")
            {
                AlchemyRecipe rec = AlchemyRecipe.GetAlchemyRecipe("PotentSleepPotion");
                AlchemyRecipe.AlchemyIngredientInfo[] lines = rec.IngredientInfo;
                sAlrfBase = (int[])AlrfCounters().Clone();
                sAlrfL0 = sAlrfStation.FindAlchemyIngredient(sAlrfSim, lines[0]);
                sAlrfL1 = sAlrfStation.FindAlchemyIngredient(sAlrfSim, lines[1]);
                sAlrfAfter = (int[])AlrfCounters().Clone();
                Dictionary<string, object> tr = Util.Obj();
                tr["line0"] = lines[0].mIngredientType + ":" + lines[0].mIngredientName; tr["line1"] = lines[1].mIngredientType + ":" + lines[1].mIngredientName;
                tr["answer0"] = sAlrfL0 == null ? "none" : sAlrfL0 == sAlrfToad ? "toadstool" : "other";
                tr["answer1"] = sAlrfL1 == null ? "none" : sAlrfL1 == sAlrfToad ? "toadstool" : "other";
                return tr;
            }
            if (op != "read") throw new McpException("alchemyreserve_force: op setup|trigger|read|undo");
            if (sAlrfAfter == null) throw new McpException("alchemyreserve_force: run op trigger before read");
            int would = sAlrfAfter[kAlrfWould] - sAlrfBase[kAlrfWould], fx = sAlrfAfter[kAlrfFixed] - sAlrfBase[kAlrfFixed], err = sAlrfAfter[kAlrfErr] - sAlrfBase[kAlrfErr];
            bool? on = ModOn("alchemyreserve");
            bool shared = sAlrfL0 == sAlrfToad && sAlrfL1 == sAlrfToad, split = sAlrfL0 == null && sAlrfL1 == sAlrfToad;
            string verdict = err > 0 ? "NOBUG" : shared && would > 0 ? "BROKEN" : split && fx > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "alchemyreserve force (switch " + (on == true ? "on" : "off") + "): " + sAlrfSim.FullName + ", one Red Toadstool, no other mushroom; PotentSleepPotion lines: mushroom -> "
                + (sAlrfL0 == null ? "none" : sAlrfL0 == sAlrfToad ? "toadstool" : "other") + ", Red Toadstools -> " + (sAlrfL1 == null ? "none" : sAlrfL1 == sAlrfToad ? "toadstool" : "other")
                + "; would " + would + ", fixed " + fx + ", errors " + err + "; verdict: " + verdict;
            res["would_35800"] = would; res["fixed_35801"] = fx; res["errors_35804"] = err;
            return res;
        }

        static void AlrfUndo()
        {
            if (sAlrfToad != null && !sAlrfToad.HasBeenDestroyed)
            {
                Inventory inv = Inventory.ParentInventory(sAlrfToad);
                if (inv != null) inv.TryToRemove(sAlrfToad);
                sAlrfToad.Destroy();
            }
            if (sAlrfStation != null && !sAlrfStation.HasBeenDestroyed) sAlrfStation.Destroy();
            foreach (KeyValuePair<Inventory, IGameObject> kv in sAlrfKept)
                if (kv.Value != null && !kv.Value.HasBeenDestroyed && kv.Key != null && !kv.Key.TryToAdd(kv.Value)) kv.Key.ForceAdd(kv.Value);
            sAlrfKept.Clear();
            sAlrfSim = null; sAlrfToad = null; sAlrfStation = null; sAlrfBase = null; sAlrfAfter = null; sAlrfL0 = null; sAlrfL1 = null;
        }
    }
}
