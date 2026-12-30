using System.Collections.Generic;

// mutant: ["another mod's value overwritten","Equals(now, bad) ? kFix : kSkip","kFix"]
// mutant: ["fixed value fixed again","if (Equals(now, want)) return kDone;","if (false) return kDone;"]
// mutant: ["twin given for a known key","string.IsNullOrEmpty(key) || known.Contains(key)","string.IsNullOrEmpty(key)"]
// mutant: ["plural twin missed","return known.Contains(key + \"s\") ? key + \"s\" : null;","return null;"]
// mutant: ["bar food with a group serving dropped","!single && !group","!single"]
// mutant: ["unbuyable item counts as cheapest","a == b || a < 0","a == b"]
// mutant: ["fish skipped in a general slot","!edible && !fish && !named","!edible && !named"]
// mutant: ["named item skipped in a general slot","!edible && !fish && !named","!edible && !fish"]
// mutant: ["general slots before specific ones","general[s] != (pass == 1)","general[s] != (pass == 0)"]
// mutant: ["inedible item used in a general slot"," || (fixd && general[s] && skipGeneral[i])",""]
// mutant: ["first match instead of the cheapest","if (Cheaper(price[i], price[best])) best = i;",";"]
// mutant: ["one item fills two slots","used[best] = true; ",""]
// mutant: ["pregnant Sim gets adult-only food","(teenOrBelow || pregnant)","teenOrBelow"]
namespace Ts3Fixes
{
    // Game-independent rules of the food data and leftovers fixes (FoodData.cs, docs/2049). Self-check: tools/selftest/fooddata.
    public static class FoodDataCore
    {
        // ---- data items: what the world-load pass does with one loaded value ----
        public const int kDone = 0, kFix = 1, kSkip = 2;

        // kDone: already the fixed value; kFix: EA's shipped bad value, fix it; kSkip: another mod changed it, left alone.
        public static int Decide(object now, object bad, object want)
        {
            if (Equals(now, want)) return kDone;
            return Equals(now, bad) ? kFix : kSkip;
        }

        // Shipped values [verified in the game's RecipeMasterList and Ingredients XML, docs/2049].
        public static readonly string[] kVegIceCream = { "IceCreamCone", "RainbowPop", "FreezerBunnyPop", "FudgePop" };  // no Is_Vegetarian
        public static readonly string[] kAdultOnlyTypo = { "MacAndCheese", "AutumnSalad", "BellagianWaffles" };  // AdultOnly "10" / "14": their RegisterCost in the wrong column
        public static readonly string[] kNeverSpoil = { "EP9Empanada", "PineappleSpear", "FriedPlantains", "CubanSandwich" };  // no Can_Spoil
        public const int kVenueCostShipped = 8;  // the placeholder VenueCost of these rows
        public static readonly string[] kVenueCostKeys = { "StuffedTurkey", "StuffedTursoykey", "BakedAngelFoodCake", "LobsterThermador", "VegetarianLobsterThermador", "PumpkinPie" };
        public static readonly int[] kVenueCostWant = { 60, 60, 80, 80, 80, 15 };  // level 9 / level 10 price; PumpkinPie its RegisterCost
        public const string kBanana = "Banana";
        public const int kBananaShipped = 0, kBananaWant = 7;  // Plum (same price 7), Lime and Watermelon give 7
        public static readonly string[] kTofuKeys = { "TofuDog", "TriTipTofuSteak" };  // want: the recipe's own prep file
        public static readonly string[] kTofuShippedClass = { "HotDog", "TriTipSteak" };
        public const string kDimSumVeg = "VegetarianDimSum", kDimSumFish = "fishFilletCod", kTofuProp = "tofu#tofuWhole";

        // barcrepes: the known key that differs from a missing key only by a trailing "s"; null when the key is known or
        // has no such twin.
        public static string Twin(string key, ICollection<string> known)
        {
            if (string.IsNullOrEmpty(key) || known.Contains(key)) return null;
            if (key[key.Length - 1] == 's' && known.Contains(key.Substring(0, key.Length - 1))) return key.Substring(0, key.Length - 1);
            return known.Contains(key + "s") ? key + "s" : null;
        }

        // barfoodflags: EA's bar menu offers a food only with a single or group serving flag; the NPC order does not ask.
        public static bool DropNoServing(bool found, bool single, bool group) { return found && !single && !group; }

        // ---- ingrpickfirst ----
        // Is price a lower than price b? -1 (not buyable) counts as the highest price.
        public static bool Cheaper(int a, int b)
        {
            if (a == b || a < 0) return false;
            return b < 0 || a < b;
        }

        // A general (abstract) slot skips an item not eaten raw (IsEdible false: fertilizer, beeswax, Glow Orbs, alchemy
        // plants), unless it is a fish (EA's fish data never sets IsEdible) or the recipe names its key.
        public static bool SkipInGeneral(bool edible, bool fish, bool named) { return !edible && !fish && !named; }

        // The item for each recipe slot (-1: none, bought); match[slot][item] (jagged: no multi-dimensional arrays in the game's Mono). Items: the cook's own first, then the fridge's, each in
        // inventory order. Fixed rule: specific slots before general ones, each the cheapest match (ties: the earlier item).
        public static int[] Pick(bool[] general, bool[][] match, int[] price, bool[] skipGeneral)
        {
            return Assign(general, match, price, skipGeneral, true);
        }

        // EA's Recipe.BuildIngredientList: slots in order, the first match.
        public static int[] EaPick(bool[] general, bool[][] match, int[] price)
        {
            return Assign(general, match, price, new bool[price.Length], false);
        }

        static int[] Assign(bool[] general, bool[][] match, int[] price, bool[] skipGeneral, bool fixd)
        {
            int[] got = new int[general.Length];
            bool[] used = new bool[price.Length];
            for (int s = 0; s < got.Length; s++) got[s] = -1;
            for (int pass = 0; pass < (fixd ? 2 : 1); pass++)
                for (int s = 0; s < got.Length; s++)
                {
                    if (fixd && general[s] != (pass == 1)) continue;
                    int best = -1;
                    for (int i = 0; i < price.Length; i++)
                    {
                        if (used[i] || !match[s][i] || (fixd && general[s] && skipGeneral[i])) continue;
                        if (best < 0) best = i;
                        if (!fixd) break;
                        if (Cheaper(price[i], price[best])) best = i;
                    }
                    if (best >= 0) { used[best] = true; got[s] = best; }
                }
            return got;
        }

        public static bool Same(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // ---- registeradultonly ----
        // EA's own rule for adult-only food (Fridge_Have, Food snack list): not for teens or younger, nor pregnant Sims.
        public static bool AdultOnlyBlocked(bool adultOnly, bool teenOrBelow, bool pregnant) { return adultOnly && (teenOrBelow || pregnant); }
    }
}
