using System;
using Ts3Fixes;

// Offline checks of FoodFixCore (mods/ts3fixes/src/FoodFix.cs, docs/2044). The mutant rows are EA's own formulas: each
// one must give the broken number the fix is there to change.
static class FoodFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // shipped Cooking skill data: Buff_<tier> (Neutral 10 .. Perfect 50)
    static int Map(int q)
    {
        switch (q)
        {
            case 5: return 10;
            case 6: return 15;
            case 7: return 20;
            case 8: return 25;
            case 9: return 30;
            case 10: return 35;
            case 11: return 50;
            default: return 0;
        }
    }

    const int Great = 8, Excellent = 9, Outstanding = 10, Perfect = 11;
    const float Star = 1.5f;  // shipped kStarChefBuffStrengthMultiplier

    // EA's UpdateQuality after an enhancement: the base tier's map entry, no bump, no Star Chef factor
    static int EaEnhanceStrength(int baseQ) { return Map(baseQ); }

    static int Main()
    {
        // household gate
        Check(FoodFixCore.Applies(true, false, false) && FoodFixCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!FoodFixCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(FoodFixCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!FoodFixCore.Applies(false, true, true) && !FoodFixCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1 + 2. tiers and strengths
        Check(FoodFixCore.kPerfect == Perfect, "kPerfect is Quality.Perfect");
        Check(FoodFixCore.Tier(Great, true, false) == Excellent, "Menu Maven: one tier");
        Check(FoodFixCore.Tier(Great, true, true) == Outstanding, "Menu Maven + EfficientChip: two tiers");
        Check(FoodFixCore.Tier(Outstanding, true, true) == Perfect, "two bumps stop at Perfect");
        Check(FoodFixCore.Tier(Perfect, true, true) == Perfect, "Perfect stays");
        Check(FoodFixCore.Tier(Great, false, false) == Great, "no perk: the base tier");
        Check(FoodFixCore.BuffTier(Outstanding, Perfect, false) == Outstanding && FoodFixCore.BuffTier(Outstanding, Perfect, true) == Perfect, "buff tier: EA's base, the fix's bumped");
        Check(FoodFixCore.Strength(30, true, Star) == 45 && FoodFixCore.Strength(35, true, Star) == 52, "Star Chef: EA's cast (30 -> 45, 35 -> 52)");
        Check(FoodFixCore.Strength(35, false, Star) == 35, "no Star Chef: the map entry");
        // the docs example: a Star Chef's Excellent meal (45, Amazing) gets a herb and reaches Outstanding points
        Check(EaEnhanceStrength(Outstanding) == 35, "mutant (EA): after the herb the meal is 35 (Great), less than before");
        Check(FoodFixCore.Strength(Map(FoodFixCore.BuffTier(Outstanding, FoodFixCore.Tier(Outstanding, false, false), true)), true, Star) == 52, "fix: Outstanding with Star Chef, 52");
        // a Menu Maven's meal whose points stay Great after Kick It Up A Notch
        Check(EaEnhanceStrength(Great) == 25, "mutant (EA): Menu Maven Excellent meal drops to Great (25) when enhanced");
        Check(FoodFixCore.Tier(Great, true, false) == Excellent, "fix: it stays Excellent");
        // Menu Maven on Outstanding points: Perfect tier
        Check(Map(FoodFixCore.BuffTier(Outstanding, Perfect, false)) == 35, "mutant (EA): a Perfect Menu Maven meal has Outstanding's 35");
        Check(Map(FoodFixCore.BuffTier(Outstanding, Perfect, true)) == 50, "fix (menumavenbuff): Perfect's 50");
        Check(FoodFixCore.Strength(Map(FoodFixCore.BuffTier(Outstanding, Perfect, true)), true, Star) == 75, "Menu Maven + Star Chef on Perfect: 75");

        // 3. naturalcooklearn
        Check(FoodFixCore.LearnRate(0.5f) == 0.05f, "shipped 0.50 (outside 'below 0.1f'): 0.05");
        Check(FoodFixCore.LearnRate(0.05f) == 0.05f && FoodFixCore.LearnRate(0.08f) == 0.08f, "a value in range is kept");
        Check(FoodFixCore.LearnRate(0.1f) == 0.05f, "0.1 is not below 0.1");
        Check(FoodFixCore.LearnRate(float.NaN) == 0.05f, "NaN: the default");
        Check(FoodFixCore.LearnChance(0.5f, 1) == 0.5f && FoodFixCore.LearnChance(0.5f, 2) <= 0f, "mutant (EA): level 1 50%, level 2+ never");
        Check(Math.Abs(FoodFixCore.LearnChance(FoodFixCore.LearnRate(0.5f), 2) - 0.9f) < 0.0001f, "fix: level 2 90%");
        Check(Math.Abs(FoodFixCore.LearnChance(FoodFixCore.LearnRate(0.5f), 10) - 0.5f) < 0.0001f, "fix: level 10 50%");

        // 4. vegretchtest: every combination, the fix only removes retches
        for (int m = 0; m < 8; m++)
        {
            bool veg = (m & 1) != 0, alt = (m & 2) != 0, started = (m & 4) != 0;
            Check(!FoodFixCore.FixRetch(veg, alt, started) || FoodFixCore.EaRetch(veg, started), "fix retches only where EA does (" + m + ")");
        }
        Check(FoodFixCore.EaRetch(true, false), "mutant (EA): a meat-free recipe cooked by a non-vegetarian retches");
        Check(!FoodFixCore.FixRetch(true, false, false) && !FoodFixCore.FixRetch(true, true, false), "fix: meat-free recipe, no retch");
        Check(FoodFixCore.EaRetch(false, true) && !FoodFixCore.FixRetch(false, true, true), "veggie version of a meat recipe: EA retches, the fix does not");
        Check(FoodFixCore.FixRetch(false, false, true) && FoodFixCore.FixRetch(false, true, false), "meat: still a retch");
        Check(FoodFixCore.VeggieVersion(false, true, true), "topic: veggie version of a meat recipe");
        Check(!FoodFixCore.VeggieVersion(false, true, false) && !FoodFixCore.VeggieVersion(false, false, true) && !FoodFixCore.VeggieVersion(true, true, true), "topic: meat plate or meat-free recipe untouched");

        // 5. foodstandveg (the buy dialog's own test)
        Check(FoodFixCore.StandDrop(true, true, true, false), "vegetarian, meat food: dropped");
        Check(!FoodFixCore.StandDrop(true, true, true, true), "vegetarian, meat-free food: kept");
        Check(!FoodFixCore.StandDrop(false, true, true, false), "not vegetarian: kept");
        Check(!FoodFixCore.StandDrop(true, false, false, false), "a drink: kept");
        Check(!FoodFixCore.StandDrop(true, true, false, false), "no recipe: left to EA");

        // 6. culinarydiscount (shipped: all restaurants 9, own 7, discount 0.5)
        Check(FoodFixCore.CulinaryCost(100, 100, true, 10, 9, 0.5f) == 50, "level 10 at another restaurant: 50");
        Check(FoodFixCore.CulinaryCost(50, 100, true, 9, 9, 0.5f) == 50, "level 9: EA's discount kept");
        Check(FoodFixCore.CulinaryCost(50, 100, true, 10, 9, 0.5f) == 50, "level 10 at its own restaurant: EA's discount, not twice");
        Check(FoodFixCore.CulinaryCost(0, 100, true, 10, 9, 0.5f) == 0, "Discount Diner / owner: 0 stays");
        Check(FoodFixCore.CulinaryCost(100, 100, false, 10, 9, 0.5f) == 100, "not Culinary: full price");
        Check(FoodFixCore.CulinaryCost(100, 100, true, 8, 9, 0.5f) == 100, "below the level: full price");
        Check(FoodFixCore.CulinaryCost(25, 25, true, 10, 9, 0.5f) == 12, "EA's cast: 25 -> 12");
        bool eaTen = 10 == 9;
        Check(!eaTen, "mutant (EA): level == 9 is false at level 10");

        // 7. nectarmealstack
        Check(FoodFixCore.MoveNectarBonus(false, true), "nectar stacked by this meal: move the second bonus");
        Check(!FoodFixCore.MoveNectarBonus(true, true) && !FoodFixCore.MoveNectarBonus(false, false), "otherwise nothing");
        int bonus = 5, meal = 20, nectar = 10;
        int eaMeal = meal + bonus + bonus, eaNectar = nectar;
        int fixMeal = eaMeal - bonus, fixNectar = eaNectar + bonus;
        Check(eaMeal == 30 && eaNectar == 10, "mutant (EA): meal +10, nectar +0");
        Check(fixMeal == 25 && fixNectar == 15 && fixMeal + fixNectar == eaMeal + eaNectar, "fix: +5 each, same total");

        // 8. restaurantcompanionmeal
        Check(FoodFixCore.CompanionSated(true, true), "vampire companion: Sated");
        Check(!FoodFixCore.CompanionSated(true, false) && !FoodFixCore.CompanionSated(false, true), "host, home meal or human: EA");

        // 9. favfoodrange: EA's pick (1 .. n-1) plus the extra roll gives every index 1/n
        bool flat = true;
        for (int n = 2; n <= 60; n++)
        {
            int[] hits = new int[n];
            for (int ea = 1; ea <= n - 1; ea++)
                for (int roll = 0; roll <= n - 1; roll++)
                    hits[FoodFixCore.FavPickFirst(roll, n) ? 0 : ea]++;
            for (int k = 0; k < n; k++) if (hits[k] != n - 1) flat = false;
        }
        Check(flat, "every installed food: 1/n (n = 2 .. 60)");
        Check(!FoodFixCore.FavPickFirst(0, 1) && !FoodFixCore.FavPickFirst(0, 0), "one food or none: EA");
        Check(!FoodFixCore.FavPickFirst(3, 54), "a roll other than 0: EA's pick");

        // 10. butlerfridge
        Check(FoodFixCore.ButlerFridge(true, true, false), "butler on an employer's lot: the employer's fridge");
        Check(!FoodFixCore.ButlerFridge(false, true, false), "a household cook: EA");
        Check(!FoodFixCore.ButlerFridge(true, false, false) && !FoodFixCore.ButlerFridge(true, true, true), "no lot household / same household: EA");
        Check(FoodFixCore.OnlyOne(new bool[] { false, true, false }) == 1, "the one Household field of the fridge type");
        Check(FoodFixCore.OnlyOne(new bool[] { true, false, true }) == -1, "two fields of the type: none taken, EA's method as it is");
        Check(FoodFixCore.OnlyOne(new bool[] { false, false }) == -1 && FoodFixCore.OnlyOne(new bool[0]) == -1, "no field of the type: EA's method as it is");
        Check(FoodFixCore.SwapHolds(true, true), "the property reads the employer's fridge back: EA's call runs with it");
        Check(!FoodFixCore.SwapHolds(true, false) && !FoodFixCore.SwapHolds(false, true), "not read back, or nothing to put back: EA's method as it is");

        Console.WriteLine("foodfix: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
