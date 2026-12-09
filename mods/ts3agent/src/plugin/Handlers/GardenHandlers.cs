using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // garden_plant (repro tendskip-check, docs/891): plants seeds on lot tiles of the selected Sim's lot, the way a spawner
    // does (soil placed, Plant.CreatePlantFromSeed), so a repro can put a plant where the player cannot reach it.
    //   {tiles: [[x, z], ...], level: 0, seed: "Tomato", weeds: true, skill: 3}
    //   tiles: lot tiles (as build_layout's origin + map tile); weeds: each plant gets weeds, so Tend Garden has two chores
    //   on it (weed, water); skill: the selected Sim's gardening level (cheat, setup only). Roots @plant0, @plant1: the
    //   plants in order, for do_interaction and reflect.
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
                Ingredient seed = Ingredient.Create(data, Sims3.Gameplay.Objects.Quality.Neutral, true, PlayerDisclosure.Exposed);
                Plant p = seed != null ? Plant.CreatePlantFromSeed(seed, soil, s) : null;
                if (seed != null) seed.Destroy();  // the plant keeps its definition and quality, not the seed
                if (p == null) { soil.Destroy(); throw new McpException("no plant from seed '" + seedName + "' at tile " + xz[0] + "," + xz[1]); }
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
            r["plants"] = made;
            r["lot"] = Util.Id(lot.LotId);
            return r;
        }
    }
}
