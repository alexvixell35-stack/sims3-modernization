using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of FoodDataCore (mods/ts3fixes/src/FoodData.cs, docs/2049). The mutant rows are EA's shipped values and
// EA's own rules: each one must give the broken result the fix is there to change.
static class FoodDataTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // one recipe's slots against the cook's items (Sim's first, then the fridge's)
    static bool[][] Match(int slots, int items, params int[] pairs)
    {
        bool[][] m = new bool[slots][];
        for (int s = 0; s < slots; s++) m[s] = new bool[items];
        for (int k = 0; k < pairs.Length; k += 2) m[pairs[k]][pairs[k + 1]] = true;
        return m;
    }

    static int Main()
    {
        // world-load rule: only EA's shipped value is changed
        Check(FoodDataCore.Decide(false, false, true) == FoodDataCore.kFix, "icecreamveg: shipped false is fixed");
        Check(FoodDataCore.Decide(true, false, true) == FoodDataCore.kDone, "already fixed: nothing to do (second world load)");
        Check(FoodDataCore.Decide(8, FoodDataCore.kVenueCostShipped, 60) == FoodDataCore.kFix, "venuecostfix: the shipped 8 becomes 60");
        Check(FoodDataCore.Decide(25, FoodDataCore.kVenueCostShipped, 60) == FoodDataCore.kSkip, "another mod's 25: left alone");
        Check(FoodDataCore.Decide(0, FoodDataCore.kBananaShipped, FoodDataCore.kBananaWant) == FoodDataCore.kFix && FoodDataCore.kBananaWant == 7, "banananectar: 0 becomes 7");
        Check(FoodDataCore.Decide(9, FoodDataCore.kBananaShipped, FoodDataCore.kBananaWant) == FoodDataCore.kSkip, "a mod's banana nectar 9 wins");
        Check(FoodDataCore.Decide("HotDog", FoodDataCore.kTofuShippedClass[0], FoodDataCore.kTofuKeys[0]) == FoodDataCore.kFix, "tofuprep: TofuDog's Recipe_Class HotDog is fixed");
        Check(FoodDataCore.Decide("MyTofuDog", FoodDataCore.kTofuShippedClass[0], FoodDataCore.kTofuKeys[0]) == FoodDataCore.kSkip, "tofuprep: a mod's own class wins");
        Check(FoodDataCore.kVenueCostKeys.Length == FoodDataCore.kVenueCostWant.Length && FoodDataCore.kTofuKeys.Length == FoodDataCore.kTofuShippedClass.Length, "tables line up");
        Check(FoodDataCore.kVegIceCream.Length == 4 && FoodDataCore.kNeverSpoil.Length == 4 && FoodDataCore.kVenueCostKeys.Length == 6 && FoodDataCore.kAdultOnlyTypo.Length == 3, "item counts as in docs/2049");
        Check(EaNonEmpty("10") && EaNonEmpty("x") && !EaNonEmpty(""), "mutant (EA): AdultOnly \"10\" (MacAndCheese) reads as adult-only, as \"x\" (ColdOne)");
        Check(FoodDataCore.Decide(true, true, false) == FoodDataCore.kFix && FoodDataCore.Decide(false, true, false) == FoodDataCore.kDone, "adultonlytypo: true is cleared once");
        bool levelPrice = true;
        for (int i = 0; i < FoodDataCore.kVenueCostWant.Length; i++) if (FoodDataCore.kVenueCostWant[i] == FoodDataCore.kVenueCostShipped) levelPrice = false;
        Check(levelPrice, "venuecostfix: every target differs from the placeholder");

        // barcrepes
        Dictionary<string, int> keys = new Dictionary<string, int>();
        keys["Crepe"] = 1; keys["Cookies"] = 1; keys["HotDog"] = 1;
        Check(!keys.ContainsKey("Crepes"), "mutant (EA): the bar's TryGetValue(\"Crepes\") misses, the menu drops it");
        Check(FoodDataCore.Twin("Cake", new string[] { "Cake", "Cakes" }) == null, "both forms known: the key stays");
        Check(FoodDataCore.Twin("Crepes", keys.Keys) == "Crepe", "Crepes -> Crepe");
        Check(FoodDataCore.Twin("Cookie", keys.Keys) == "Cookies", "the other way: Cookie -> Cookies");
        Check(FoodDataCore.Twin("Crepe", keys.Keys) == null && FoodDataCore.Twin("HotDog", keys.Keys) == null, "a known key stays");
        Check(FoodDataCore.Twin("EP9Bagel", keys.Keys) == null && FoodDataCore.Twin("", keys.Keys) == null && FoodDataCore.Twin("s", keys.Keys) == null, "no twin: left (pack not installed)");

        // barfoodflags
        Check(FoodDataCore.DropNoServing(true, false, false), "Burrito: no serving flag, dropped");
        Check(!FoodDataCore.DropNoServing(true, true, false) && !FoodDataCore.DropNoServing(true, false, true), "a single or group flag: kept");
        Check(!FoodDataCore.DropNoServing(false, false, false), "a key with no recipe: left to barcrepes");

        // ingrpickfirst: TriTip = Steak, Vegetable, Potato. Items: Potato (7, Sim), Steak (20), Carrot (5)
        bool[] triGeneral = { false, true, false };
        int[] triPrice = { 7, 20, 5 };
        bool[][] tri = Match(3, 3, 0, 1, 1, 0, 1, 2, 2, 0);
        int[] ea = FoodDataCore.EaPick(triGeneral, tri, triPrice);
        Check(ea[0] == 1 && ea[1] == 0 && ea[2] == -1, "mutant (EA): Vegetable eats the Potato, the Potato slot is bought");
        int[] fx = FoodDataCore.Pick(triGeneral, tri, triPrice, new bool[3]);
        Check(fx[0] == 1 && fx[2] == 0 && fx[1] == 2, "fix: Potato to its slot, the Carrot to Vegetable");
        Check(!FoodDataCore.Same(ea, fx), "the two picks differ, so the fix acts");
        // only the Potato and the Steak: one slot is bought either way, the specific one is kept
        int[] fx2 = FoodDataCore.Pick(triGeneral, Match(3, 2, 0, 1, 1, 0, 2, 0), new int[] { 7, 20 }, new bool[2]);
        Check(fx2[2] == 0 && fx2[1] == -1, "fix: the general slot is bought, not the named Potato");

        // cheapest match: Fruit slot, Lifefruit (25, Sim) then Apple (4)
        int[] fruitEa = FoodDataCore.EaPick(new bool[] { true }, Match(1, 2, 0, 0, 0, 1), new int[] { 25, 4 });
        Check(fruitEa[0] == 0, "mutant (EA): the Lifefruit goes into the pancakes");
        Check(FoodDataCore.Pick(new bool[] { true }, Match(1, 2, 0, 0, 0, 1), new int[] { 25, 4 }, new bool[2])[0] == 1, "fix: the Apple");
        Check(FoodDataCore.Pick(new bool[] { true }, Match(1, 2, 0, 0, 0, 1), new int[] { -1, 30 }, new bool[2])[0] == 1, "not buyable (-1) counts as the highest price");
        Check(FoodDataCore.Pick(new bool[] { true }, Match(1, 2, 0, 0, 0, 1), new int[] { 9, 9 }, new bool[2])[0] == 0, "a tie: the earlier item (the Sim's before the fridge's)");
        Check(FoodDataCore.Cheaper(4, 25) && !FoodDataCore.Cheaper(25, 4) && FoodDataCore.Cheaper(30, -1) && !FoodDataCore.Cheaper(-1, 30) && !FoodDataCore.Cheaper(-1, -1) && !FoodDataCore.Cheaper(0, 0), "price order");

        // inedible items in a general slot: Glow Orbs (64) and a Carrot (5) for Vegetable; horse fertilizer (0) for Ingredient
        bool glowSkip = FoodDataCore.SkipInGeneral(false, false, false);
        Check(glowSkip, "Glow Orbs (IsEdible false): skipped by a general slot");
        Check(FoodDataCore.EaPick(new bool[] { true }, Match(1, 2, 0, 0, 0, 1), new int[] { 64, 5 })[0] == 0, "mutant (EA): the Glow Orbs go in");
        Check(FoodDataCore.Pick(new bool[] { true }, Match(1, 2, 0, 0, 0, 1), new int[] { 64, 5 }, new bool[] { true, false })[0] == 1, "fix: the Carrot");
        Check(FoodDataCore.Pick(new bool[] { true }, Match(1, 1, 0, 0), new int[] { 0 }, new bool[] { true })[0] == -1, "fix: horse fertilizer alone stays out, the slot is bought");
        Check(FoodDataCore.EaPick(new bool[] { true }, Match(1, 1, 0, 0), new int[] { 0 })[0] == 0, "mutant (EA): StewSurprise takes the horse fertilizer");
        Check(!FoodDataCore.SkipInGeneral(false, true, false), "a fish (EA's fish data has IsEdible false): never skipped");
        Check(!FoodDataCore.SkipInGeneral(false, false, true), "an item the recipe names (Pumpkin in Pumpkin Pie): not skipped");
        Check(!FoodDataCore.SkipInGeneral(true, false, false), "an edible item: not skipped");
        Check(FoodDataCore.Pick(new bool[] { false }, Match(1, 1, 0, 0), new int[] { 9 }, new bool[] { true })[0] == 0, "a specific slot takes its item even when inedible");
        // nothing to fix: EA's pick is kept as is
        Check(FoodDataCore.Same(FoodDataCore.EaPick(new bool[] { false, true }, Match(2, 2, 0, 0, 1, 1), new int[] { 3, 3 }),
            FoodDataCore.Pick(new bool[] { false, true }, Match(2, 2, 0, 0, 1, 1), new int[] { 3, 3 }, new bool[2])), "same pick: EA's call runs");
        Check(FoodDataCore.Pick(new bool[0], new bool[0][], new int[0], new bool[0]).Length == 0, "no slots");

        // registeradultonly
        Check(FoodDataCore.AdultOnlyBlocked(true, true, false), "ColdOne for a teen: hidden");
        Check(FoodDataCore.AdultOnlyBlocked(true, false, true), "ColdOne for a pregnant adult: hidden");
        Check(!FoodDataCore.AdultOnlyBlocked(true, false, false), "ColdOne for an adult: listed");
        Check(!FoodDataCore.AdultOnlyBlocked(false, true, false), "other food for a teen: listed");
        Check(EaRegisterLists(true, 3), "mutant (EA): the register lists a RegisterCost 3 adult-only snack for a teen");
        Check(!EaRegisterLists(true, 0), "fix: with RegisterValue 0 during the call EA's own test skips it");

        Console.WriteLine("fooddata: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }

    // XmlDbRow.GetIsNonEmpty, how EA reads AdultOnly (Recipe(XmlDbRow))
    static bool EaNonEmpty(string v) { return !string.IsNullOrEmpty(v); }

    // EA's register list test (ShoppingRegister / FoodStoreRegister): IsAvailableFor (always true for a snack) and
    // RegisterValue > 0; no adult-only test
    static bool EaRegisterLists(bool snack, int registerValue) { return snack && registerValue > 0; }
}
