using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Tutorial;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;
using Sims3.UI.CAS;

namespace Ts3Fixes
{
    // Food fixes (docs/2044). Ten EA defects in cooking, eating and buying food. Each fix is a base switch (default on,
    // never a household, selected or unknown-scope Sim) plus an `...hh` switch (default on: each is an EA bug and the
    // fix keeps EA's own path) that widens it; favfoodrange has no hh switch (it acts when a Sim is generated).
    // simler90's core has the same code [verified, decompiled]. Rules: FoodFixCore.cs, tools/selftest/foodfix. Nothing
    // saved. Every hook is installed at load (no switch gate), so each fix's detection runs the same way with its runtime
    // switch off: then it counts "would" and EA's result stays. Counters (block 23200-23239): [23200] errors (all ten);
    // would / fixed pairs: foodenhancekeep 23201/23202, menumavenbuff 23203/23204, naturalcooklearn 23205/23206,
    // vegretchtest retch 23207/23208 and meat topic 23209/23210, foodstandveg 23211/23212 (items), culinarydiscount
    // 23213/23214, nectarmealstack 23215/23216, restaurantcompanionmeal 23217/23218, favfoodrange 23219/23220 (would: a
    // generated Sim's roll that cannot pick index 0; fixed: index 0 picked), butlerfridge 23221/23222. Check: FoodFixCheck
    // ("status", "result"); forced repros: ForceFoodHandlers.cs in ts3agent.
    //
    // 1. foodenhancekeep: CookingProcess.UpdateQuality recomputes Quality and BuffStrength from the food points only. An
    //    enhancement (Kick It Up A Notch, Super Spice, herb, honey) drops the preparer's Menu Maven / EfficientChip tier
    //    and the Star Chef factor SetQualityAndFoodPoints gave. After EA's UpdateQuality outside the cook step the
    //    preparer's tier and factor are put back.
    // 2. menumavenbuff: SetQualityAndFoodPoints takes BuffStrength from the tier before the Menu Maven / EfficientChip
    //    bump; everywhere else EA keeps BuffStrength = map[Quality]. After EA's method the bumped tier's strength is used.
    // 3. naturalcooklearn: Recipe.LearnFromEating's rate per recipe level ships as 0.50, its own comment says below 0.1
    //    (code default 0.05): level 2+ recipes are never learned. EA's method runs with 0.05 (a data typo fix).
    // 4. vegretchtest: ServingContainerSingle.BeforeEatingCallback retches at a meat-free recipe cooked by a
    //    non-vegetarian. EA's two sibling tests are used: no retch unless the recipe has meat. Also the veggie version of
    //    a meat recipe no longer gives vegetarian bystanders "Disgusted By Meat" (FinishedEatingCallback).
    // 5. foodstandveg: an autonomous buy at a concessions or resort food stand picks any food, meat for a vegetarian too
    //    (the buy dialog and the Food Truck skip it). GetAvailibleFoodGuids drops meat items for a vegetarian.
    // 6. culinarydiscount: Restaurant.GetCostForSim gives the all-restaurants Culinary discount at exactly the tuned level
    //    (shipped 9): level 10 loses it. Above that level a full price gets EA's discount. The method is swapped by
    //    RhHhCostHook (CloudedRabbitHoleHousehold.cs), which carries this fix.
    // 7. nectarmealstack: BuffMeal.OnAddition adds the nectar bonus to the meal twice, the nectar's never. The second
    //    bonus is moved to the nectar (BuffGoodNectar.OnAddition, the mirror, gives each one).
    // 8. restaurantcompanionmeal: RestaurantInteraction.AddCostAndBuffsForOtherSims adds Meal, which Buff.ShouldAdd refuses
    //    for a vampire (Meal's DisallowedOccults = Vampire), so a vampire companion gets no moodlet; the host path
    //    (EatHere.AddMealBuffAndSolveHunger) gives Sated. BuffMeal.ShouldAdd for a vampire in EatInRestaurantWith adds
    //    Sated; Meal stays refused as in EA.
    // 9. favfoodrange: SimDescription.RandomizePreferences picks index 1 .. n-1 of the installed food list; index 0 is a
    //    food (Bellagian Waffles), not None. It gets its 1/n share.
    // 10. butlerfridge: Recipe.UseUpIngredientsForOneServing reads the cook's household fridge; a butler's is the service
    //    NPC household, so the employer's fridge is never used and every ingredient is bought (billed to the employer by
    //    EA's own butler branch). For a butler EA's method runs while the butler's household holds the employer's fridge.
    public static partial class Fixes
    {
        static int sFodLearn;  // of v0.3.6, used only by the kept released bodies
        static int sFodNectar;  // of v0.3.6, used only by the kept released bodies
        static int sFodTopic;  // of v0.3.6, used only by the kept released bodies
        // FodLearnSwap of v0.3.6, used only by the kept released bodies
        static bool FodLearnSwap(Sim learner, out float shipped)
        {
            shipped = 0f;
            if (!ShortcutOn("naturalcooklearn") || learner == null || learner.TraitManager == null || !learner.TraitManager.HasElement(TraitNames.NaturalCook)) return false;
            float now = TraitTuning.NaturalCookTraitChanceToLearnRecipe;
            float want = FoodFixCore.LearnRate(now);
            if (want == now || !FoodFixCore.Applies(true, ShortcutOn("naturalcooklearnhh"), IsPlayerSim(learner))) return false;
            shipped = now;
            sFodLearnRate.SetValue(null, want);
            sFodLearn++;
            return true;
        }

        // FodNectarAfter of v0.3.6, used only by the kept released bodies
        static void FodNectarAfter(BuffManager bm, BuffInstance bi, BuffGoodNectar.BuffInstanceGoodNectar n)
        {
            if (!FoodFixCore.MoveNectarBonus(false, n.HasStacked) || !(bi is BuffMeal.BuffInstanceMeal) || bm.GetElement(BuffNames.GoodNectar) != n) return;
            int bonus = BuffGoodNectar.kFoodNectarBonus;
            bi.mEffectValue -= bonus;  // the new meal is not in the mood yet: BuffManager adds its value after OnAddition
            bm.ChangeMoodValue(n, n.mEffectValue + bonus);  // the live nectar: EA's setter moves the mood with it
            sFodNectar++;
        }

        // FodNectarBefore of v0.3.6, used only by the kept released bodies
        static BuffGoodNectar.BuffInstanceGoodNectar FodNectarBefore(BuffManager bm)
        {
            if (bm == null || !ShortcutOn("nectarmealstack")) return null;
            BuffGoodNectar.BuffInstanceGoodNectar n = bm.GetElement(BuffNames.GoodNectar) as BuffGoodNectar.BuffInstanceGoodNectar;
            if (n == null || n.HasStacked) return null;
            if (!FoodFixCore.Applies(true, ShortcutOn("nectarmealstackhh"), IsPlayerSim(bm.Actor))) return null;
            return n;
        }

        // FodTopicAfter of v0.3.6, used only by the kept released bodies
        static void FodTopicAfter(List<Sim> fresh)
        {
            foreach (Sim o in fresh)
            {
                if (o == null || o.HasBeenDestroyed || !ActiveTopic.HasTopic(o, kFodTopic)) continue;
                ActiveTopic.RemoveTopicFromSim(o, kFodTopic);
                sFodTopic++;
            }
        }

        // FodTopicBefore of v0.3.6, used only by the kept released bodies
        static List<Sim> FodTopicBefore(ServingContainerSingle s, Sim sim)
        {
            if (!ShortcutOn("vegretchtest") || sim == null) return null;
            CookingProcess cp = s.CookingProcess;
            if (cp == null || cp.Recipe == null || cp.Recipe.IsSnack || !FoodFixCore.VeggieVersion(cp.Recipe.IsVegetarian, cp.Recipe.HasVegetarianAlternative, cp.StartedByVegetarian)) return null;
            Lot lot = sim.LotCurrent;
            if (lot == null) return null;
            bool hh = ShortcutOn("vegretchtesthh");
            List<Sim> fresh = null;
            foreach (Sim o in lot.GetSims())
            {
                if (o == null || o.RoomId != sim.RoomId || o.TraitManager == null || !o.TraitManager.HasElement(TraitNames.Vegetarian) || ActiveTopic.HasTopic(o, kFodTopic)) continue;
                if (!FoodFixCore.Applies(true, hh, IsPlayerSim(o))) continue;
                if (fresh == null) fresh = new List<Sim>();
                fresh.Add(o);
            }
            return fresh;
        }

        static int sFodErrors;  // of v0.3.6, used only by the kept released bodies
        static int sFodFridge;  // of v0.3.6, used only by the kept released bodies
        static int sFodSated;  // of v0.3.6, used only by the kept released bodies
        static readonly FieldInfo sFodStarMult = typeof(CookingProcess).GetField("kStarChefBuffStrengthMultiplier", kStaticAll);
        static readonly FieldInfo sFodLearnRate = typeof(TraitTuning).GetField("kNaturalCookTraitChanceToLearnRecipe", kStaticAll);
        static readonly Type sFodCompanion = typeof(Restaurant).Assembly.GetType("Sims3.Gameplay.Objects.RabbitHoles.EatInRestaurantWith");
        const string kFodTopic = "Disgusted By Meat";
        static int sFodCook;  // > 0 inside SetQualityAndFoodPoints (its own UpdateQuality calls stay EA's)
        static bool sFodCostOwn;  // GetCostForSim swapped here (RhHhCostHook), not by CloudedRabbitHoleHousehold
        static int sFodLogFrom = -1, sFodLogTo = -1;  // ApplyFood's Patch lines in the applied log (Patch adds one per call)
        const int kFodErrors = 23200, kFodKeepWould = 23201, kFodKeep = 23202, kFodMavenWould = 23203, kFodMaven = 23204, kFodLearnWould = 23205,
            kFodLearn = 23206, kFodRetchWould = 23207, kFodRetch = 23208, kFodTopicWould = 23209, kFodTopicFixed = 23210, kFodStandWould = 23211,
            kFodStand = 23212, kFodDiscountWould = 23213, kFodDiscount = 23214, kFodNectarWould = 23215, kFodNectar = 23216, kFodSatedWould = 23217,
            kFodSated = 23218, kFodFavWould = 23219, kFodFav = 23220, kFodFridgeWould = 23221, kFodFridge = 23222;
        static void FodCount(int slot) { PatchCounters()[slot]++; }

        // after ApplyCloudedRabbitHoleHousehold: GetCostForSim is swapped once, by whichever runs (sHkCost)
        static void ApplyFood()
        {
            if (sFodStarMult == null) AppliedLog().Add("foodenhancekeep: not found: CookingProcess.kStarChefBuffStrengthMultiplier (Star Chef meals left to EA)");
            if (sFodLearnRate == null) AppliedLog().Add("naturalcooklearn: not found: TraitTuning.kNaturalCookTraitChanceToLearnRecipe");
            if (sFodCompanion == null) AppliedLog().Add("restaurantcompanionmeal: not found: EatInRestaurantWith");
            sFodLogFrom = AppliedLog().Count;
            Patch(typeof(CookingProcess), "SetQualityAndFoodPoints", new Type[] { typeof(Sim), typeof(CookingProcess), typeof(ICookingAppliance) }, typeof(FodCookHook), "CookHook", "CookOrig");
            Patch(typeof(CookingProcess), "UpdateQuality", Type.EmptyTypes, typeof(FodQualityHook), "QualityHook", "QualityOrig");
            if (sFodLearnRate != null) Patch(typeof(Recipe), "LearnFromEating", new Type[] { typeof(Sim) }, typeof(FodLearnHook), "LearnHook", "LearnOrig");
            Patch(typeof(ServingContainerSingle), "BeforeEatingCallback", new Type[] { typeof(Sim) }, typeof(FodEatHook), "BeforeHook", "BeforeOrig");
            Patch(typeof(ServingContainerSingle), "FinishedEatingCallback", new Type[] { typeof(Sim) }, typeof(FodEatHook), "FinishedHook", "FinishedOrig");
            Type[] guids = new Type[] { typeof(BaseFoodStand.FoodType), typeof(Sim) };
            Patch(typeof(ConcessionsStand), "GetAvailibleFoodGuids", guids, typeof(FodStandHook), "ConcessionsHook", "ConcessionsOrig");
            Patch(typeof(ResortFoodStand), "GetAvailibleFoodGuids", guids, typeof(FodStandHook), "ResortHook", "ResortOrig");
            if (!sHkCost) sFodCostOwn = Patch(typeof(Restaurant), "GetCostForSim", new Type[] { typeof(Sim), typeof(int) }, typeof(RhHhCostHook), "CostHook", "CostOrig");
            Patch(typeof(BuffMeal), "OnAddition", new Type[] { typeof(BuffManager), typeof(BuffInstance), typeof(bool) }, typeof(FodMealHook), "AddHook", "AddOrig");
            if (sFodCompanion != null) Patch(typeof(BuffMeal), "ShouldAdd", new Type[] { typeof(BuffManager), typeof(MoodAxis), typeof(int) }, typeof(FodMealHook), "ShouldHook", "ShouldOrig");
            Patch(typeof(SimDescription), "RandomizePreferences", Type.EmptyTypes, typeof(FodPrefHook), "PrefHook", "PrefOrig");
            Patch(typeof(Recipe), "UseUpIngredientsForOneServing", new Type[] { typeof(Sim), typeof(List<Ingredient>).MakeByRefType() }, typeof(FodFridgeHook), "UseHook", "UseOrig");
            sFodLogTo = AppliedLog().Count;
        }

        // ---- 1. foodenhancekeep / 2. menumavenbuff ------------------------------------------------------------------
        // The preparer's tier and buff strength for the meal's current food points, by EA's cook-step rules.
        static bool FodTier(SimDescription cook, CookingProcess p, bool bumpBuff, out int baseQ, out int tier, out int strength)
        {
            baseQ = 0; tier = 0; strength = 0;
            if (cook == null || cook.SkillManager == null || p.Recipe == null) return false;
            Cooking skill = cook.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
            if (skill == null) return false;  // EA's cook step sets nothing either
            bool star = skill.IsStarChef();
            if (star && sFodStarMult == null) return false;
            baseQ = (int)Cooking.GetQualityFromFoodPoints(p.Recipe, p.FoodPoints);
            tier = FoodFixCore.Tier(baseQ, skill.IsMenuMaven(), cook.TraitManager != null && cook.TraitManager.HasElement(TraitNames.EfficientChip));
            int mapped = 0;
            if (!Cooking.MealQualityToBuffStrengthMap.TryGetValue((Quality)FoodFixCore.BuffTier(baseQ, tier, bumpBuff), out mapped)) return false;
            strength = FoodFixCore.Strength(mapped, star, star ? (float)sFodStarMult.GetValue(null) : 1f);
            return true;
        }

        static void FodMaven(Sim cook, CookingProcess p, ICookingAppliance appliance)
        {
            if (cook == null || p == null || p.FoodState == FoodCookState.Burnt || appliance is FutureFoodSynthesizer) return;
            int baseQ = 0, tier = 0, want = 0;
            if (!FodTier(cook.SimDescription, p, true, out baseQ, out tier, out want)) return;  // read-only, the same off and on
            if (tier == baseQ || (int)p.Quality != tier || want == p.BuffStrength) return;  // no bump, or not EA's result
            if (!ShortcutOn("menumavenbuff")) { FodCount(kFodMavenWould); return; }  // EA's strength kept
            if (!FoodFixCore.Applies(true, ShortcutOn("menumavenbuffhh"), IsPlayerSim(cook))) return;
            p.BuffStrength = want;
            FodCount(kFodMaven);
        }

        static void FodKeep(CookingProcess p)
        {
            if (p.FoodState == FoodCookState.Burnt || p.ObjectClickedOn is IFutureFoodSynthesizer) return;
            SimDescription cook = p.Preparer as SimDescription;
            if (cook == null) return;
            bool player = IsPlayerDesc(cook);
            bool bump = ShortcutOn("menumavenbuff") && FoodFixCore.Applies(true, ShortcutOn("menumavenbuffhh"), player);
            int baseQ = 0, tier = 0, want = 0;
            if (!FodTier(cook, p, bump, out baseQ, out tier, out want)) return;
            if (tier == (int)p.Quality && want == p.BuffStrength) return;  // EA's recompute lost nothing
            if (!ShortcutOn("foodenhancekeep")) { FodCount(kFodKeepWould); return; }  // EA's recompute kept
            if (!FoodFixCore.Applies(true, ShortcutOn("foodenhancekeephh"), player)) return;
            p.Quality = (Quality)tier;
            p.BuffStrength = want;
            FodCount(kFodKeep);
        }

        public class FodCookHook
        {
            public static void CookHook(Sim cook, CookingProcess p, ICookingAppliance applianceUsed)
            {
                sFodCook++;
                try { CookOrig(cook, p, applianceUsed); }
                finally { sFodCook--; }
                try { FodMaven(cook, p, applianceUsed); } catch (Exception) { FodCount(kFodErrors); }
            }

            // CookHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public static void CookHook_v036(Sim cook, CookingProcess p, ICookingAppliance applianceUsed)
            {
                sFodCook++;
                try { CookOrig(cook, p, applianceUsed); }
                finally { sFodCook--; }
                try { FodMaven(cook, p, applianceUsed); } catch (Exception) { sFodErrors++; }
            }
            public static void CookOrig(Sim cook, CookingProcess p, ICookingAppliance applianceUsed) { } // receives CookingProcess.SetQualityAndFoodPoints's original header
        }

        public class FodQualityHook
        {
            public void QualityHook()
            {
                QualityOrig();
                if (sFodCook != 0) return;
                try { FodKeep((CookingProcess)(object)this); } catch (Exception) { FodCount(kFodErrors); }
            }

            // QualityHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void QualityHook_v036()
            {
                QualityOrig();
                if (sFodCook != 0) return;
                try { FodKeep((CookingProcess)(object)this); } catch (Exception) { sFodErrors++; }
            }
            public void QualityOrig() { } // receives CookingProcess.UpdateQuality's original header
        }

        // ---- 3. naturalcooklearn -----------------------------------------------------------------------------------
        // would: a Natural Cook eats a recipe of level 1+ while the shipped rate is outside its range (EA's chance is lower)
        static bool FodLearnSwap(Recipe r, Sim learner, out float shipped)
        {
            shipped = 0f;
            if (learner == null || learner.TraitManager == null || !learner.TraitManager.HasElement(TraitNames.NaturalCook)) return false;
            float now = TraitTuning.NaturalCookTraitChanceToLearnRecipe;
            float want = FoodFixCore.LearnRate(now);
            if (want == now) return false;
            if (!ShortcutOn("naturalcooklearn")) { if (r != null && r.CookingSkillLevelRequired > 0) FodCount(kFodLearnWould); return false; }
            if (!FoodFixCore.Applies(true, ShortcutOn("naturalcooklearnhh"), IsPlayerSim(learner))) return false;
            shipped = now;
            sFodLearnRate.SetValue(null, want);
            FodCount(kFodLearn);
            return true;
        }

        public class FodLearnHook
        {
            public void LearnHook(Sim learner)
            {
                float shipped = 0f;
                bool swap = false;
                try { swap = FodLearnSwap((Recipe)(object)this, learner, out shipped); } catch (Exception) { FodCount(kFodErrors); swap = false; }
                if (!swap) { LearnOrig(learner); return; }
                try { LearnOrig(learner); }
                finally { sFodLearnRate.SetValue(null, shipped); }
            }

            // LearnHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void LearnHook_v036(Sim learner)
            {
                float shipped = 0f;
                bool swap = false;
                try { swap = FodLearnSwap(learner, out shipped); } catch (Exception) { sFodErrors++; swap = false; }
                if (!swap) { LearnOrig(learner); return; }
                try { LearnOrig(learner); }
                finally { sFodLearnRate.SetValue(null, shipped); }
            }
            public void LearnOrig(Sim learner) { } // receives Recipe.LearnFromEating's original header
        }

        // ---- 4. vegretchtest ---------------------------------------------------------------------------------------
        static bool FodRetchSkip(ServingContainerSingle s, Sim sim)
        {
            if (sim == null) return false;
            CookingProcess cp = s.CookingProcess;
            if (cp == null || cp.Recipe == null) return false;
            Recipe r = cp.Recipe;
            if (!FoodFixCore.EaRetch(r.IsVegetarian, cp.StartedByVegetarian) || FoodFixCore.FixRetch(r.IsVegetarian, r.HasVegetarianAlternative, cp.StartedByVegetarian)) return false;
            if (!sim.HasTrait(TraitNames.Vegetarian)) return false;
            if (!ShortcutOn("vegretchtest")) { FodCount(kFodRetchWould); return false; }  // EA's retch runs
            if (!FoodFixCore.Applies(true, ShortcutOn("vegretchtesthh"), IsPlayerSim(sim))) return false;
            FodCount(kFodRetch);
            return true;
        }

        // vegetarians in the eater's room who would get "Disgusted By Meat" for the veggie version of a meat recipe; the
        // same scan off (on: only those the scope allows), so FodTopicAfter can count would
        static List<Sim> FodTopicBefore(ServingContainerSingle s, Sim sim, bool on)
        {
            if (sim == null) return null;
            CookingProcess cp = s.CookingProcess;
            if (cp == null || cp.Recipe == null || cp.Recipe.IsSnack || !FoodFixCore.VeggieVersion(cp.Recipe.IsVegetarian, cp.Recipe.HasVegetarianAlternative, cp.StartedByVegetarian)) return null;
            Lot lot = sim.LotCurrent;
            if (lot == null) return null;
            bool hh = ShortcutOn("vegretchtesthh");
            List<Sim> fresh = null;
            foreach (Sim o in lot.GetSims())
            {
                if (o == null || o.RoomId != sim.RoomId || o.TraitManager == null || !o.TraitManager.HasElement(TraitNames.Vegetarian) || ActiveTopic.HasTopic(o, kFodTopic)) continue;
                if (on && !FoodFixCore.Applies(true, hh, IsPlayerSim(o))) continue;
                if (fresh == null) fresh = new List<Sim>();
                fresh.Add(o);
            }
            return fresh;
        }

        static void FodTopicAfter(List<Sim> fresh, bool on)
        {
            foreach (Sim o in fresh)
            {
                if (o == null || o.HasBeenDestroyed || !ActiveTopic.HasTopic(o, kFodTopic)) continue;
                if (!on) { FodCount(kFodTopicWould); continue; }  // EA's topic kept
                ActiveTopic.RemoveTopicFromSim(o, kFodTopic);
                FodCount(kFodTopicFixed);
            }
        }

        public class FodEatHook
        {
            public void BeforeHook(Sim sim)
            {
                bool skip = false;
                try { skip = FodRetchSkip((ServingContainerSingle)(object)this, sim); } catch (Exception) { FodCount(kFodErrors); skip = false; }
                if (!skip) BeforeOrig(sim);  // EA's body is the retch alone
            }

            // BeforeHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void BeforeHook_v036(Sim sim)
            {
                bool skip = false;
                try { skip = FodRetchSkip((ServingContainerSingle)(object)this, sim); } catch (Exception) { sFodErrors++; skip = false; }
                if (!skip) BeforeOrig(sim);  // EA's body is the retch alone
            }
            public void BeforeOrig(Sim sim) { } // receives ServingContainerSingle.BeforeEatingCallback's original header

            public void FinishedHook(Sim sim)
            {
                List<Sim> fresh = null;
                bool on = false;
                try { on = ShortcutOn("vegretchtest"); fresh = FodTopicBefore((ServingContainerSingle)(object)this, sim, on); } catch (Exception) { FodCount(kFodErrors); fresh = null; }
                FinishedOrig(sim);
                if (fresh == null) return;
                try { FodTopicAfter(fresh, on); } catch (Exception) { FodCount(kFodErrors); }
            }

            // FinishedHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void FinishedHook_v036(Sim sim)
            {
                List<Sim> fresh = null;
                try { fresh = FodTopicBefore((ServingContainerSingle)(object)this, sim); } catch (Exception) { sFodErrors++; fresh = null; }
                FinishedOrig(sim);
                if (fresh == null) return;
                try { FodTopicAfter(fresh); } catch (Exception) { sFodErrors++; }
            }
            public void FinishedOrig(Sim sim) { } // receives ServingContainerSingle.FinishedEatingCallback's original header
        }

        // ---- 5. foodstandveg ---------------------------------------------------------------------------------------
        static void FodStandFilter(BaseFoodStand stand, List<ushort> l, Sim sim)
        {
            if (l == null || l.Count == 0 || sim == null || sim.TraitManager == null || !sim.TraitManager.HasElement(TraitNames.Vegetarian)) return;
            bool on = ShortcutOn("foodstandveg");
            if (on && !FoodFixCore.Applies(true, ShortcutOn("foodstandveghh"), IsPlayerSim(sim))) return;
            Dictionary<ushort, BaseFoodStand.BaseFoodData> data = stand.FoodStandData;
            if (data == null) return;
            for (int i = l.Count - 1; i >= 0; i--)
            {
                BaseFoodStand.BaseFoodData d = null;
                Recipe r = null;
                if (!data.TryGetValue(l[i], out d) || d == null) continue;
                bool food = d.FoodType == BaseFoodStand.FoodType.Food || d.FoodType == BaseFoodStand.FoodType.IceCream;
                bool found = food && d.RecipeKey != null && Recipe.NameToRecipeHash.TryGetValue(d.RecipeKey, out r) && r != null;
                if (!FoodFixCore.StandDrop(true, food, found, found && r.IsVegetarian)) continue;
                if (!on) { FodCount(kFodStandWould); continue; }  // EA's list kept: the meat item stays
                l.RemoveAt(i);
                FodCount(kFodStand);
            }
        }

        public class FodStandHook
        {
            public List<ushort> ConcessionsHook(BaseFoodStand.FoodType foodType, Sim sim)
            {
                List<ushort> l = ConcessionsOrig(foodType, sim);
                try { FodStandFilter((BaseFoodStand)(object)this, l, sim); } catch (Exception) { FodCount(kFodErrors); }
                return l;
            }

            // ConcessionsHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public List<ushort> ConcessionsHook_v036(BaseFoodStand.FoodType foodType, Sim sim)
            {
                List<ushort> l = ConcessionsOrig(foodType, sim);
                try { FodStandFilter((BaseFoodStand)(object)this, l, sim); } catch (Exception) { sFodErrors++; }
                return l;
            }
            public List<ushort> ConcessionsOrig(BaseFoodStand.FoodType foodType, Sim sim) { return null; } // receives ConcessionsStand.GetAvailibleFoodGuids's original header

            public List<ushort> ResortHook(BaseFoodStand.FoodType foodType, Sim sim)
            {
                List<ushort> l = ResortOrig(foodType, sim);
                try { FodStandFilter((BaseFoodStand)(object)this, l, sim); } catch (Exception) { FodCount(kFodErrors); }
                return l;
            }

            // ResortHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public List<ushort> ResortHook_v036(BaseFoodStand.FoodType foodType, Sim sim)
            {
                List<ushort> l = ResortOrig(foodType, sim);
                try { FodStandFilter((BaseFoodStand)(object)this, l, sim); } catch (Exception) { sFodErrors++; }
                return l;
            }
            public List<ushort> ResortOrig(BaseFoodStand.FoodType foodType, Sim sim) { return null; } // receives ResortFoodStand.GetAvailibleFoodGuids's original header
        }

        // ---- 6. culinarydiscount (called by RhHhCostHook) ----------------------------------------------------------
        static int FodCulinaryCost(Sim sim, int normalCost, int ea)
        {
            if (ea != normalCost || sim == null) return ea;
            Career c = sim.OccupationAsCareer;
            if (!(c is Culinary) || c.CurLevel == null) return ea;
            int want = FoodFixCore.CulinaryCost(ea, normalCost, true, c.CurLevel.Level, Culinary.kLevelToGetDiscountAtAllRestaurants, Culinary.kChefDiscount);
            if (want == ea) return ea;
            if (!ShortcutOn("culinarydiscount")) { FodCount(kFodDiscountWould); return ea; }  // EA's full price kept
            if (!FoodFixCore.Applies(true, ShortcutOn("culinarydiscounthh"), IsPlayerSim(sim))) return ea;
            FodCount(kFodDiscount);
            return want;
        }

        // ---- 7. nectarmealstack / 8. restaurantcompanionmeal -------------------------------------------------------
        // the same lookup off (one GetElement per meal buff); on: only within the scope
        static BuffGoodNectar.BuffInstanceGoodNectar FodNectarBefore(BuffManager bm, bool on)
        {
            if (bm == null) return null;
            BuffGoodNectar.BuffInstanceGoodNectar n = bm.GetElement(BuffNames.GoodNectar) as BuffGoodNectar.BuffInstanceGoodNectar;
            if (n == null || n.HasStacked) return null;
            if (on && !FoodFixCore.Applies(true, ShortcutOn("nectarmealstackhh"), IsPlayerSim(bm.Actor))) return null;
            return n;
        }

        static void FodNectarAfter(BuffManager bm, BuffInstance bi, BuffGoodNectar.BuffInstanceGoodNectar n, bool on)
        {
            if (!FoodFixCore.MoveNectarBonus(false, n.HasStacked) || !(bi is BuffMeal.BuffInstanceMeal) || bm.GetElement(BuffNames.GoodNectar) != n) return;
            if (!on) { FodCount(kFodNectarWould); return; }  // EA's double bonus on the meal kept
            int bonus = BuffGoodNectar.kFoodNectarBonus;
            bi.mEffectValue -= bonus;  // the new meal is not in the mood yet: BuffManager adds its value after OnAddition
            bm.ChangeMoodValue(n, n.mEffectValue + bonus);  // the live nectar: EA's setter moves the mood with it
            FodCount(kFodNectar);
        }

        static bool FodCompanionSated(BuffManager bm)
        {
            if (bm == null || sFodCompanion == null) return false;
            Sim s = bm.Actor;
            if (s == null || s.SimDescription == null || !s.SimDescription.IsVampire) return false;
            InteractionInstance ci = s.CurrentInteraction;
            if (!FoodFixCore.CompanionSated(true, ci != null && ci.GetType() == sFodCompanion)) return false;
            if (!ShortcutOn("restaurantcompanionmeal")) { FodCount(kFodSatedWould); return false; }  // EA's refused Meal kept
            return FoodFixCore.Applies(true, ShortcutOn("restaurantcompanionmealhh"), IsPlayerSim(s));
        }

        public class FodMealHook
        {
            public void AddHook(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                BuffGoodNectar.BuffInstanceGoodNectar n = null;
                bool on = false;
                try { on = ShortcutOn("nectarmealstack"); n = FodNectarBefore(bm, on); } catch (Exception) { FodCount(kFodErrors); n = null; }
                AddOrig(bm, bi, travelReaddition);
                if (n == null) return;
                try { FodNectarAfter(bm, bi, n, on); } catch (Exception) { FodCount(kFodErrors); }
            }

            // AddHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void AddHook_v036(BuffManager bm, BuffInstance bi, bool travelReaddition)
            {
                BuffGoodNectar.BuffInstanceGoodNectar n = null;
                try { n = FodNectarBefore(bm); } catch (Exception) { sFodErrors++; n = null; }
                AddOrig(bm, bi, travelReaddition);
                if (n == null) return;
                try { FodNectarAfter(bm, bi, n); } catch (Exception) { sFodErrors++; }
            }
            public void AddOrig(BuffManager bm, BuffInstance bi, bool travelReaddition) { } // receives BuffMeal.OnAddition's original header

            public bool ShouldHook(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                bool sated = false;
                try { sated = FodCompanionSated(bm); } catch (Exception) { FodCount(kFodErrors); sated = false; }
                if (!sated) return ShouldOrig(bm, axisEffected, moodValue);
                try { bm.AddElement(BuffNames.Sated, Origin.FromReceivingVampireNutrients); }  // EatHere.AddMealBuffAndSolveHunger's vampire branch
                catch (Exception) { FodCount(kFodErrors); return ShouldOrig(bm, axisEffected, moodValue); }
                FodCount(kFodSated);
                return false;
            }

            // ShouldHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool ShouldHook_v036(BuffManager bm, MoodAxis axisEffected, int moodValue)
            {
                bool sated = false;
                try { sated = FodCompanionSated(bm); } catch (Exception) { sFodErrors++; sated = false; }
                if (!sated) return ShouldOrig(bm, axisEffected, moodValue);
                try { bm.AddElement(BuffNames.Sated, Origin.FromReceivingVampireNutrients); }  // EatHere.AddMealBuffAndSolveHunger's vampire branch
                catch (Exception) { sFodErrors++; return ShouldOrig(bm, axisEffected, moodValue); }
                sFodSated++;
                return false;
            }
            public bool ShouldOrig(BuffManager bm, MoodAxis axisEffected, int moodValue) { return false; } // receives BuffMeal.ShouldAdd's original header
        }

        // ---- 9. favfoodrange ---------------------------------------------------------------------------------------
        static void FodFavFood(SimDescription d)
        {
            if (d.Household != null && IsPlayerDesc(d)) return;  // generation: no household yet
            Array list = CASCharacter.GetInstalledFavoriteFoodList();
            int n = list == null ? 0 : list.Length;
            if (n < 2) return;
            if (!ShortcutOn("favfoodrange")) { FodCount(kFodFavWould); return; }  // EA's roll (index 1 .. n-1) kept; no extra roll off
            if (!FoodFixCore.FavPickFirst(RandomUtil.GetInt(0, n - 1), n)) return;
            d.FavoriteFood = (FavoriteFoodType)list.GetValue(0);
            FodCount(kFodFav);
        }

        public class FodPrefHook
        {
            public void PrefHook()
            {
                PrefOrig();
                try { FodFavFood((SimDescription)(object)this); } catch (Exception) { FodCount(kFodErrors); }
            }

            // PrefHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public void PrefHook_v036()
            {
                PrefOrig();
                try { FodFavFood((SimDescription)(object)this); } catch (Exception) { sFodErrors++; }
            }
            public void PrefOrig() { } // receives SimDescription.RandomizePreferences's original header
        }

        // ---- 10. butlerfridge --------------------------------------------------------------------------------------
        // EA's UseUpIngredientsForOneServing always runs; it reads the cook's household fridge. For a butler cooking on
        // the employer's lot, the butler's service household holds the employer's fridge object for the length of EA's
        // call (the Household field behind SharedFridgeInventory, found by its type), then its own again. EA's method does
        // the rest: the pick, the removal from that fridge, the buying and EA's own butler billing of the employer.
        static readonly PropertyInfo sFodFridgeProp = typeof(Household).GetProperty("SharedFridgeInventory", kInstAll);
        static readonly FieldInfo sFodFridgeField = FodFridgeField();

        static FieldInfo FodFridgeField()
        {
            if (sFodFridgeProp == null) return null;
            FieldInfo[] fs = typeof(Household).GetFields(kInstAll);
            bool[] hit = new bool[fs.Length];
            for (int i = 0; i < fs.Length; i++) hit[i] = fs[i].FieldType == sFodFridgeProp.PropertyType;
            int k = FoodFixCore.OnlyOne(hit);
            return k < 0 ? null : fs[k];
        }

        // The employer's household whose fridge the butler cooks with, or null (EA's method as it is).
        static Household FodButlerEmployer(Sim sim)
        {
            if (sim == null || !(sim.Service is Butler) || sFodFridgeField == null) return null;
            if (sim.Household == null || sim.Household.SharedFridgeInventory == null) return null;  // EA's own first test stays EA's
            Lot lot = sim.LotCurrent;
            Household h = lot == null ? null : lot.Household;
            if (!FoodFixCore.ButlerFridge(true, h != null, h == sim.Household)) return null;
            if (h.SharedFridgeInventory == null || h.SharedFridgeInventory.Inventory == null) return null;
            if (!ShortcutOn("butlerfridge")) { FodCount(kFodFridgeWould); return null; }  // EA's body with the service household's fridge
            if (!FoodFixCore.Applies(true, ShortcutOn("butlerfridgehh"), h == Household.ActiveHousehold || IsPlayerSim(sim))) return null;
            return h;
        }

        // Puts the employer's fridge object in the butler's household; returns the household's own (to put back), or null
        // when nothing was changed (the property did not read the swapped object back: put back at once).
        static object FodFridgeIn(Household own, Household employer)
        {
            object keep = sFodFridgeField.GetValue(own);
            sFodFridgeField.SetValue(own, sFodFridgeField.GetValue(employer));
            if (FoodFixCore.SwapHolds(keep != null, ReferenceEquals(own.SharedFridgeInventory, employer.SharedFridgeInventory))) return keep;
            sFodFridgeField.SetValue(own, keep);
            return null;
        }

        // KEPT COPY (docs/2049 §8, fact request R7-IPF): the rest of EA's Recipe.UseUpIngredientsForOneServing after its
        // CalculateCost, from his PR. The fixed pick replaces the pick inside EA's CalculateCost / BuildIngredientList;
        // those run on the autonomy worker (AutShadowChaLists), so they are not swapped, and no input to EA's method makes
        // its first-match pick give this one. Entered only when FddPick's pick differs from EA's.
        static bool FodUseUpPicked(Sim sim, Sims3.Gameplay.Inventory fridge, List<Ingredient> toRemoveFromSim, List<Ingredient> toRemoveFromFridge, List<IngredientData> remainingIngredients, int num, ref List<Ingredient> chosenIngredients)
        {
            Sims3.Gameplay.Inventory inventory = fridge;
            Sims3.Gameplay.Inventory inventory2 = sim.Inventory;
            if (num == int.MinValue)
            {
                return false;
            }
            foreach (Ingredient item in toRemoveFromSim)
            {
                inventory2.RemoveByForce(item);
            }
            foreach (Ingredient item2 in toRemoveFromFridge)
            {
                inventory.RemoveByForce(item2);
            }
            chosenIngredients.AddRange(toRemoveFromSim);
            chosenIngredients.AddRange(toRemoveFromFridge);
            if (num > 0)
            {
                foreach (IngredientData item3 in remainingIngredients)
                {
                    IngredientData data = item3;
                    if (item3.IsAbstract)
                    {
                        data = IngredientData.GetCheapestIngredientOfAbstractType(item3.Key, true);
                    }
                    Ingredient ingredient = Ingredient.Create(data, Recipe.kFridgeQualityOfIngredientsPurchased, false, false, PlayerDisclosure.Exposed);
                    if (ingredient != null)
                    {
                        chosenIngredients.Add(ingredient);
                    }
                }
                if (sim.Service is Butler)
                {
                    Household household = sim.Household;
                    if (sim.LotCurrent.Household != null)
                    {
                        household = sim.LotCurrent.Household;
                    }
                    if (num > household.FamilyFunds)
                    {
                        household.UnpaidBills += num;
                        sim.ShowTNSIfSelectable(Localization.LocalizeString("Gameplay/Objects/CookingObjects/Food:NotEnoughMoneyUnpaidBills", sim, num), StyledNotification.NotificationStyle.kGameMessageNegative, ObjectGuid.InvalidObjectGuid, sim.ObjectId);
                    }
                    else
                    {
                        household.ModifyFamilyFunds(-num);
                        Tutorialette.TriggerLesson(Lessons.Groceries, sim);
                    }
                }
                else if (num > sim.FamilyFunds)
                {
                    sim.UnpaidBills += num;
                    sim.ShowTNSIfSelectable(Localization.LocalizeString("Gameplay/Objects/CookingObjects/Food:NotEnoughMoneyUnpaidBills", sim, num), StyledNotification.NotificationStyle.kGameMessageNegative, ObjectGuid.InvalidObjectGuid, sim.ObjectId);
                }
                else
                {
                    sim.ModifyFunds(-num);
                    Tutorialette.TriggerLesson(Lessons.Groceries, sim);
                }
            }
            return true;
        }

        public class FodFridgeHook
        {
            public bool UseHook(Sim sim, ref List<Ingredient> chosenIngredients)
            {
                Household employer = null, own = null;
                object keep = null;
                try { employer = FodButlerEmployer(sim); } catch (Exception) { FodCount(kFodErrors); employer = null; }
                // ingrpickfirst (FoodData.cs): his kept copy of the rest of EA's method, only when the fixed pick differs
                Sims3.Gameplay.Inventory fridge = null;
                List<Ingredient> toSim = null, toFridge = null;
                List<IngredientData> left = null;
                int cost = 0;
                bool picked = false;
                try { picked = FddPickPlan((Recipe)(object)this, sim, employer, out fridge, out toSim, out toFridge, out left, out cost); } catch (Exception) { FddCount("ingrpickfirst", kFddErr); picked = false; }
                if (picked)
                {
                    if (employer != null) FodCount(kFodFridge);
                    return FodUseUpPicked(sim, fridge, toSim, toFridge, left, cost, ref chosenIngredients);
                }
                try { if (employer != null) { own = sim.Household; keep = FodFridgeIn(own, employer); } }
                catch (Exception) { FodCount(kFodErrors); keep = null; }
                if (keep == null) return UseOrig(sim, ref chosenIngredients);
                FodCount(kFodFridge);
                try { return UseOrig(sim, ref chosenIngredients); }
                finally { try { sFodFridgeField.SetValue(own, keep); } catch (Exception) { FodCount(kFodErrors); } }
            }

            // UseHook as released in v0.3.6, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021-old-hook-bodies.md). Frozen: its code stays as released.
            public bool UseHook_v036(Sim sim, ref List<Ingredient> chosenIngredients)
            {
                Household employer = null, own = null;
                object keep = null;
                try { employer = FodButlerEmployer(sim); } catch (Exception) { sFodErrors++; employer = null; }
                // ingrpickfirst (FoodData.cs): his kept copy of the rest of EA's method, only when the fixed pick differs
                Sims3.Gameplay.Inventory fridge = null;
                List<Ingredient> toSim = null, toFridge = null;
                List<IngredientData> left = null;
                int cost = 0;
                bool picked = false;
                try { picked = FddPickPlan((Recipe)(object)this, sim, employer, out fridge, out toSim, out toFridge, out left, out cost); } catch (Exception) { sFddErrors++; picked = false; }
                if (picked)
                {
                    if (employer != null) sFodFridge++;
                    return FodUseUpPicked(sim, fridge, toSim, toFridge, left, cost, ref chosenIngredients);
                }
                try { if (employer != null) { own = sim.Household; keep = FodFridgeIn(own, employer); } }
                catch (Exception) { sFodErrors++; keep = null; }
                if (keep == null) return UseOrig(sim, ref chosenIngredients);
                sFodFridge++;
                try { return UseOrig(sim, ref chosenIngredients); }
                finally { try { sFodFridgeField.SetValue(own, keep); } catch (Exception) { sFodErrors++; } }
            }
            public bool UseOrig(Sim sim, ref List<Ingredient> chosenIngredients) { return false; } // receives Recipe.UseUpIngredientsForOneServing's original header
        }

        // ---- check -------------------------------------------------------------------------------------------------
        // the swaps Patch refused, with its reason ("Target.Method: reason"; "; " between them)
        static string FodMissed()
        {
            if (sFodLogFrom < 0 || sFodLogTo < sFodLogFrom) return "not-applied";
            List<object> log = AppliedLog();
            List<string> m = new List<string>();
            for (int i = sFodLogFrom; i < sFodLogTo && i < log.Count; i++)
            {
                string s = log[i] as string;
                if (s != null && !s.EndsWith(": ok")) m.Add(s);
            }
            return m.Count == 0 ? "none" : string.Join("; ", m.ToArray());
        }

        static string FodSw(string name) { return (ShortcutOn(name) ? "1" : "0") + (ShortcutOn(name + "hh") ? "1" : "0"); }

        // 'status': hooks in place (12 on a full install: the 12 Patch calls of ApplyFood, GetCostForSim maybe swapped by
        // CloudedRabbitHoleHousehold), the swaps refused (missed=, with Patch's reason) and, per fix, how often it
        // acted this session: enhanced meals
        // that kept the preparer's tier, Menu Maven strengths, learn calls at the fixed rate, retches skipped, topics
        // taken back, stand items dropped, discounts, nectar bonuses moved, companions Sated, waffle picks, butler
        // fridge uses.
        //   'result': one line per fix "<sw> result (switch on|off): would <slot>=<n>, fixed <slot>=<n>, errors 23200=<n>"
        //   (each also to ts3native.log with DiagLine, for the queue's logRequire); lines joined with " | ".
        static readonly string[] sFodSw = { "foodenhancekeep", "menumavenbuff", "naturalcooklearn", "vegretchtest", "foodstandveg", "culinarydiscount",
            "nectarmealstack", "restaurantcompanionmeal", "favfoodrange", "butlerfridge" };
        static readonly int[] sFodWould = { kFodKeepWould, kFodMavenWould, kFodLearnWould, kFodRetchWould, kFodStandWould, kFodDiscountWould,
            kFodNectarWould, kFodSatedWould, kFodFavWould, kFodFridgeWould };

        static string FodResult()
        {
            int[] c = PatchCounters();
            List<string> lines = new List<string>();
            for (int i = 0; i < sFodSw.Length; i++)
            {
                int w = sFodWould[i];
                string line = sFodSw[i] + " result (switch " + (ShortcutOn(sFodSw[i]) ? "on" : "off") + "): would " + w + "=" + c[w] + ", fixed " + (w + 1) + "=" + c[w + 1];
                if (w == kFodRetchWould) line += ", topic would " + kFodTopicWould + "=" + c[kFodTopicWould] + ", topic fixed " + kFodTopicFixed + "=" + c[kFodTopicFixed];
                line += ", errors " + kFodErrors + "=" + c[kFodErrors];
                DiagLine(line);
                lines.Add(line);
            }
            return string.Join(" | ", lines.ToArray());
        }

        public static string FoodFixCheck(string op)
        {
            if (op == "result") return FodResult();
            if (op != "status") return "foodfix <status|result>";
            int[] c = PatchCounters();
            int hooks = EpSwapCount(typeof(FodCookHook)) + EpSwapCount(typeof(FodQualityHook)) + EpSwapCount(typeof(FodLearnHook)) + EpSwapCount(typeof(FodEatHook))
                + EpSwapCount(typeof(FodStandHook)) + EpSwapCount(typeof(RhHhCostHook)) + EpSwapCount(typeof(FodMealHook)) + EpSwapCount(typeof(FodPrefHook))
                + EpSwapCount(typeof(FodFridgeHook));
            string missing = (sFodStarMult == null ? " CookingProcess.kStarChefBuffStrengthMultiplier" : "") + (sFodLearnRate == null ? " TraitTuning.kNaturalCookTraitChanceToLearnRecipe" : "")
                + (sFodCompanion == null ? " EatInRestaurantWith" : "");
            return "foodfix: status hooks=" + hooks + "/12 missed=" + FodMissed() + " cost-hook=" + (sFodCostOwn ? "food" : sHkCost ? "rhhh" : "none")
                + " foodenhancekeep=" + c[kFodKeep] + " menumavenbuff=" + c[kFodMaven] + " naturalcooklearn=" + c[kFodLearn] + " vegretchtest=" + c[kFodRetch]
                + " meat-topics=" + c[kFodTopicFixed] + " foodstandveg=" + c[kFodStand] + " culinarydiscount=" + c[kFodDiscount] + " nectarmealstack=" + c[kFodNectar]
                + " restaurantcompanionmeal=" + c[kFodSated] + " favfoodrange=" + c[kFodFav] + " butlerfridge=" + c[kFodFridge] + " errors=" + c[kFodErrors]
                + " not-found=" + (missing.Length == 0 ? "none" : missing.Trim())
                + " switches=" + FodSw("foodenhancekeep") + FodSw("menumavenbuff") + FodSw("naturalcooklearn") + FodSw("vegretchtest") + FodSw("foodstandveg")
                + FodSw("culinarydiscount") + FodSw("nectarmealstack") + FodSw("restaurantcompanionmeal") + FodSw("butlerfridge") + (ShortcutOn("favfoodrange") ? "1" : "0");
        }
    }
}
