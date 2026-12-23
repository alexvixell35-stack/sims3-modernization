namespace Ts3Fixes
{
    // Game-independent rules of the food fixes (FoodFix.cs, docs/2044). Self-check: tools/selftest/foodfix.
    public static class FoodFixCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. foodenhancekeep / 2. menumavenbuff ----
        public const int kPerfect = 11;  // Quality.Perfect

        // EA's cook-time tier bumps (CookingProcess.SetQualityAndFoodPoints): Menu Maven, then EfficientChip, one tier
        // each, none past Perfect.
        public static int Tier(int baseQ, bool menuMaven, bool chip)
        {
            int q = baseQ;
            if (q != kPerfect && menuMaven) q++;
            if (q != kPerfect && chip) q++;
            return q;
        }

        // The tier whose map entry gives the buff strength: EA reads the tier before the bumps; menumavenbuff the bumped one.
        public static int BuffTier(int baseQ, int tier, bool bumpBuff) { return bumpBuff ? tier : baseQ; }

        // The buff strength from the map entry, times the Star Chef factor the way EA casts it.
        public static int Strength(int mapped, bool starChef, float starMult) { return starChef ? (int)(starMult * (float)mapped) : mapped; }

        // ---- 3. naturalcooklearn ----
        public const float kLearnRateDefault = 0.05f;  // TraitTuning.kNaturalCookTraitChanceToLearnRecipe's code default

        // The rate per recipe level: the tunable's own comment says "below 0.1f"; a value outside that (the shipped 0.50)
        // is a typo, the code default is used instead.
        public static float LearnRate(float shipped) { return shipped < 0.1f ? shipped : kLearnRateDefault; }

        // EA's chance (Recipe.LearnFromEating).
        public static float LearnChance(float rate, int level) { return 1f - rate * (float)level; }

        // ---- 4. vegretchtest ----
        // EA's test in ServingContainerSingle.BeforeEatingCallback.
        public static bool EaRetch(bool recipeVeg, bool startedByVeg) { return !recipeVeg || !startedByVeg; }

        // The test of EA's two siblings (TraitFunctions.VegetarianTraitEatingMeatCallback, Food's eat score).
        public static bool FixRetch(bool recipeVeg, bool hasVegAlt, bool startedByVeg) { return !recipeVeg && (!hasVegAlt || !startedByVeg); }

        // The plate is the meat-free version of a meat recipe: EA still gives bystanders "Disgusted By Meat".
        public static bool VeggieVersion(bool recipeVeg, bool hasVegAlt, bool startedByVeg) { return !recipeVeg && hasVegAlt && startedByVeg; }

        // ---- 5. foodstandveg ----
        // An item the stand's own buy dialog hides from a vegetarian (meat food or ice cream).
        public static bool StandDrop(bool vegetarian, bool foodOrIceCream, bool recipeFound, bool recipeVeg)
        {
            return vegetarian && foodOrIceCream && recipeFound && !recipeVeg;
        }

        // ---- 6. culinarydiscount ----
        // Restaurant.GetCostForSim gives the all-restaurants discount only at exactly that level. Above it, a price EA
        // left at full gets the discount, as EA computes it.
        public static int CulinaryCost(int ea, int normal, bool culinary, int level, int allLevel, float discount)
        {
            if (culinary && level > allLevel && ea == normal) return (int)((float)normal * discount);
            return ea;
        }

        // ---- 7. nectarmealstack ----
        // BuffMeal.OnAddition's second branch ran this call: the nectar was not stacked before, it is now.
        public static bool MoveNectarBonus(bool nectarStackedBefore, bool nectarStackedAfter) { return !nectarStackedBefore && nectarStackedAfter; }

        // ---- 8. restaurantcompanionmeal ----
        // A companion eating at a restaurant (EatInRestaurantWith) gets EA's host rule: a vampire gets Sated, not Meal.
        public static bool CompanionSated(bool vampire, bool companionEating) { return vampire && companionEating; }

        // ---- 9. favfoodrange ----
        // SimDescription.RandomizePreferences picks index 1 .. n-1 of the installed list; index 0 is a real food, not
        // None. Taking index 0 when an extra roll of 0 .. n-1 is 0 makes every index 1/n.
        public static bool FavPickFirst(int roll, int n) { return n > 1 && roll == 0; }

        // ---- 10. butlerfridge ----
        // Recipe.UseUpIngredientsForOneServing reads the cook's own household fridge; a butler's is the service NPC
        // household. The employer's (the lot's household, the one EA bills) is used instead.
        public static bool ButlerFridge(bool butler, bool lotHasHousehold, bool sameHousehold) { return butler && lotHasHousehold && !sameHousehold; }

        // The butler's household holds the employer's fridge object for EA's call only when the household field behind
        // SharedFridgeInventory is the one field of that type (index; -1: none or more than one, EA's method as it is) and
        // the property reads the swapped object back.
        public static int OnlyOne(bool[] hit)
        {
            int k = -1;
            for (int i = 0; i < hit.Length; i++)
                if (hit[i]) { if (k >= 0) return -1; k = i; }
            return k;
        }

        public static bool SwapHolds(bool hadOwn, bool readsEmployer) { return hadOwn && readsEmployer; }
    }
}
// mutant: ["two fields of the type: the first is taken", "if (hit[i]) { if (k >= 0) return -1; k = i; }", "if (hit[i] && k < 0) k = i;"]
// mutant: ["two fields of the type: the last is taken", "if (hit[i]) { if (k >= 0) return -1; k = i; }", "if (hit[i]) k = i;"]
// mutant: ["swap kept though the property does not read it back", "public static bool SwapHolds(bool hadOwn, bool readsEmployer) { return hadOwn && readsEmployer; }", "public static bool SwapHolds(bool hadOwn, bool readsEmployer) { return hadOwn; }"]
// mutant: ["swap kept with no fridge of its own to put back", "public static bool SwapHolds(bool hadOwn, bool readsEmployer) { return hadOwn && readsEmployer; }", "public static bool SwapHolds(bool hadOwn, bool readsEmployer) { return readsEmployer; }"]
// mutant: ["butler on his own household lot", "return butler && lotHasHousehold && !sameHousehold;", "return butler && lotHasHousehold;"]
