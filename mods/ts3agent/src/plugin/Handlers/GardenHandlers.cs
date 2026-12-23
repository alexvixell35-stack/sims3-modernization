using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // garden_plant (repro tendskip-check, docs/895): plants seeds on lot tiles of the selected Sim's lot, the way a spawner
    // does (soil placed, Plant.CreatePlantFromSeed), so a repro can put a plant where the player cannot reach it.
    //   {tiles: [[x, z], ...], level: 0, seed: "Tomato", weeds: true, skill: 3}
    //   tiles: lot tiles (as build_layout's origin + map tile); weeds: each plant gets weeds, so Tend Garden has two chores
    //   on it (weed, water); skill: the selected Sim's gardening level (cheat, setup only). Roots @plant0, @plant1: the
    //   plants in order, for do_interaction and reflect.
    //   npc_lot: true: on the home of another household instead.
    //   box: {type: "LightFloorLamp", name: "lamp", plant: 0} (repro tendclip-check, docs/895 §2): the 8 tiles round that plant
    //   each get one object of that class (catalogue name hint first), set on the tile centre without a placement search,
    //   so the plant is closed in by objects, not walls. Answer "box": the objects placed; gate on its count (8).
    public static partial class Handlers
    {
        static readonly List<Plant> sGardenPlants = new List<Plant>();

        static void RegisterGarden()
        {
            Dispatcher.Register("garden_plant", GardenPlant);
            AddRoot("plant0", delegate { return sGardenPlants.Count > 0 ? sGardenPlants[0] : null; });
            AddRoot("plant1", delegate { return sGardenPlants.Count > 1 ? sGardenPlants[1] : null; });
        }

        static object GardenPlant(Args a)
        {
            Sim s = PlumbBob.SelectedActor;
            if (s == null) throw new McpException("no selected Sim");
            Lot lot = s.LotCurrent;
            if (a.Bool("npc_lot", false))  // the occupied home with the lowest id that is not the active household's (repro plant-alarm-repair)
            {
                lot = null;
                foreach (Lot l in LotManager.AllLots)
                    if (l != null && l.IsResidentialLot && l.Household != null && l.Household != s.Household && (lot == null || l.LotId < lot.LotId)) lot = l;
                if (lot == null) throw new McpException("no occupied NPC home");
            }
            if (lot == null || lot.IsWorldLot) throw new McpException("the selected Sim is on no lot");
            string seedName = a.Str("seed", "Tomato");
            IngredientData data;
            if (!IngredientData.NameToDataMap.TryGetValue(seedName, out data)) throw new McpException("no ingredient '" + seedName + "'");
            int level = (int)a.Long("level", 0);
            bool weeds = a.Bool("weeds", true);
            if (a.Has("skill"))
            {
                Gardening g = s.SkillManager.AddElement(SkillNames.Gardening) as Gardening;
                if (g != null) g.ForceSkillLevelUp((int)a.Long("skill"));
            }
            sGardenPlants.Clear();
            List<object> made = new List<object>();
            foreach (object t in a.List("tiles"))
            {
                List<object> xz = t as List<object>;
                if (xz == null || xz.Count < 2) throw new McpException("tiles: [[x, z], ...]");
                Vector3 pos = SwTile(lot, xz, level);
                Soil soil = Soil.Create(false);
                if (soil == null) throw new McpException("no soil");
                soil.SetPosition(pos);
                soil.AddToWorld();
                soil.SetOwnerLot(lot);
                soil.SetPlanted();
                Ingredient seed = Ingredient.Create(data, Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed);
                Plant p = seed != null ? Plant.CreatePlantFromSeed(seed, soil, s) : null;
                // the plant owns the seed from here on: EA's load clean-up deletes a plant whose seed is gone
                if (p == null) { if (seed != null) seed.Destroy(); soil.Destroy(); throw new McpException("no plant from seed '" + seedName + "' at tile " + xz[0] + "," + xz[1]); }
                if (!p.IsDataValid()) throw new McpException("the plant at tile " + xz[0] + "," + xz[1] + " has no valid seed: the next load would delete it");
                p.UpdateHealth();
                if (weeds) p.HasWeeds = true;
                sGardenPlants.Add(p);
                Dictionary<string, object> o = Util.Obj();
                o["id"] = p.ObjectId.Value.ToString();
                o["type"] = p.GetType().Name;
                o["at"] = Pos(p.Position);
                o["room"] = p.RoomId;
                o["weeds"] = p.HasWeeds;
                made.Add(o);
            }
            Dictionary<string, object> r = Util.Obj();
            if (a.Has("box")) { Dictionary<string, object> bx = a.Raw("box") as Dictionary<string, object>; if (bx == null) throw new McpException("box: {type, name, plant}"); r["box"] = GardenBox(lot, bx, level); }
            r["plants"] = made;
            r["lot"] = Util.Id(lot.LotId);
            return r;
        }

        // one object of the class on each of the 8 tiles round plant `plant`
        static List<object> GardenBox(Lot lot, Dictionary<string, object> box, int level)
        {
            string type = box.ContainsKey("type") ? Convert.ToString(box["type"]) : "LightFloorLamp";  // EA's floor lamp class (FloorLamp names no game type)
            string hint = (box.ContainsKey("name") ? Convert.ToString(box["name"]) : "lamp").ToLowerInvariant();
            int idx = box.ContainsKey("plant") ? Convert.ToInt32(box["plant"]) : 0;
            if (idx < 0 || idx >= sGardenPlants.Count) throw new McpException("box: no plant " + idx);
            ResourceKey key = ResourceKey.kInvalidResourceKey;
            bool found = false;
            List<BuildBuyProduct> named = new List<BuildBuyProduct>(), rest = new List<BuildBuyProduct>();
            foreach (BuildBuyProduct p in Catalog()) ((p.CatalogName ?? "").ToLowerInvariant().IndexOf(hint) >= 0 ? named : rest).Add(p);
            named.AddRange(rest);
            int tries = 0;
            foreach (BuildBuyProduct p in named)
            {
                if (++tries > 800) break;
                GameObject g = null;
                try { g = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (g == null) continue;
                bool hit = IsOfTypeName(g.GetType(), type);
                try { g.Destroy(); } catch (Exception) { }
                if (hit) { key = p.ProductResourceKey; found = true; break; }
            }
            if (!found) throw new McpException("box: no catalogue product makes a " + type);
            LotLocation at = LotLocation.Invalid;
            World.GetLotLocationAtFloor(sGardenPlants[idx].Position, ref at);
            List<object> placed = new List<object>();
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0) continue;
                    List<object> t = new List<object>();
                    t.Add(at.mX + dx); t.Add(at.mZ + dz);
                    Vector3 pos = SwTile(lot, t, level);
                    GameObject g = GlobalFunctions.CreateObjectOutOfWorld(key) as GameObject;
                    if (g == null) continue;
                    g.SetPosition(pos);
                    g.SetForward(Vector3.UnitZ);
                    g.AddToWorld();
                    CreatedObjects().Add(g.ObjectId.Value);  // remove_objects takes them out again
                    Dictionary<string, object> o = Util.Obj();
                    o["id"] = g.ObjectId.Value.ToString();
                    o["type"] = g.GetType().Name;
                    o["at"] = Pos(g.Position);
                    placed.Add(o);
                }
            return placed;
        }
    }
}
