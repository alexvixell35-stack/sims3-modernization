using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // TEST-ONLY read for the forced repro fooddata-force-{off,on} (docs/2049, ts3fixes icecreamveg, barcrepes, tofuprep,
    // venuecostfix, banananectar, neverspoil, adultonlytypo). food_data_probe {}: reads the loaded game data the fixes
    // change at world load, through EA's own accessors (Recipe.NameToRecipeHash, IngredientData.NameToDataMap, the bar
    // menus in Bartending.sData), and changes nothing. The answer's "line" is the verdict line; a recipe that is not
    // installed reads "-" and is not counted in the n/m totals.
    public static partial class Handlers
    {
        static void RegisterFoodDataProbe()
        {
            Dispatcher.Register("food_data_probe", FoodDataProbe);
        }

        static readonly string[] kFdpIceCream = { "IceCreamCone", "RainbowPop", "FreezerBunnyPop", "FudgePop" };
        static readonly string[] kFdpNeverSpoil = { "EP9Empanada", "PineappleSpear", "FriedPlantains", "CubanSandwich" };
        static readonly string[] kFdpAdultOnly = { "MacAndCheese", "AutumnSalad", "BellagianWaffles" };
        static readonly string[] kFdpVenueCost = { "StuffedTurkey", "StuffedTursoykey", "BakedAngelFoodCake", "LobsterThermador", "VegetarianLobsterThermador", "PumpkinPie" };
        static readonly string[] kFdpTofu = { "TofuDog", "TriTipTofuSteak" };

        delegate bool FdpFlag(Recipe r);

        // "true count/installed count"
        static string FdpCount(string[] keys, FdpFlag flag)
        {
            int n = 0, m = 0;
            foreach (string k in keys)
            {
                Recipe r;
                if (!Recipe.NameToRecipeHash.TryGetValue(k, out r) || r == null) continue;
                m++;
                if (flag(r)) n++;
            }
            return n + "/" + m;
        }

        static int FdpFish(Dictionary<Slot, string> d)
        {
            int n = 0;
            if (d != null) foreach (KeyValuePair<Slot, string> e in d) if (e.Value == "fishFilletCod") n++;
            return n;
        }

        static object FoodDataProbe(Args a)
        {
            List<string> p = new List<string>();
            p.Add("icecream-veg " + FdpCount(kFdpIceCream, delegate (Recipe r) { return r.IsVegetarian; }));
            // bar menus: "Crepes" entries (no such recipe key) and "Crepe" entries
            int crepes = 0, crepe = 0, bars = 0;
            FieldInfo dataF = typeof(Bartending).GetField("sData", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            System.Collections.IDictionary data = dataF == null ? null : dataF.GetValue(null) as System.Collections.IDictionary;
            if (data != null)
                foreach (object v in data.Values)
                {
                    Bartending.BarData bd = v as Bartending.BarData;
                    if (bd == null || bd.Foods == null) continue;
                    bars++;
                    foreach (string f in bd.Foods) { if (f == "Crepes") crepes++; else if (f == "Crepe") crepe++; }
                }
            p.Add("bar-menus " + bars + " Crepes=" + crepes + " Crepe=" + crepe + " crepes-key " + (Recipe.NameToRecipeHash.ContainsKey("Crepes") ? "yes" : "no"));
            List<string> cls = new List<string>();
            foreach (string k in kFdpTofu)
            {
                Recipe r;
                cls.Add(k + "=" + (Recipe.NameToRecipeHash.TryGetValue(k, out r) && r != null ? r.RecipeClassName : "-"));
            }
            Recipe dim;
            string fish = "-";
            if (Recipe.NameToRecipeHash.TryGetValue("VegetarianDimSum", out dim) && dim != null)
            {
                int n = FdpFish(dim.FoodTrayArrangement);
                if (dim.CuttingBoardPrepSteps != null) foreach (CuttingBoardPrepStep s in dim.CuttingBoardPrepSteps) if (s != null) n += FdpFish(s.PropLayout);
                fish = n.ToString();
            }
            p.Add("tofu-class " + string.Join(" ", cls.ToArray()) + " dimsum-fish-props " + fish);
            List<string> vc = new List<string>();
            foreach (string k in kFdpVenueCost)
            {
                Recipe r;
                vc.Add(Recipe.NameToRecipeHash.TryGetValue(k, out r) && r != null ? r.VenueValue.ToString() : "-");
            }
            p.Add("venuecost " + string.Join(",", vc.ToArray()));
            IngredientData banana;
            p.Add("banana-nectar " + (IngredientData.NameToDataMap.TryGetValue("Banana", out banana) && banana != null ? banana.NectarValue.ToString() : "-"));
            p.Add("can-spoil " + FdpCount(kFdpNeverSpoil, delegate (Recipe r) { return r.CanSpoil; }));
            p.Add("adult-only " + FdpCount(kFdpAdultOnly, delegate (Recipe r) { return r.AdultOnly; }));
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "food_data_probe: " + string.Join("; ", p.ToArray());
            return res;
        }
    }
}
