using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Household choices that stop or go wrong at the first obstacle (docs/9601). Four switches, all ON by default. No tuning
    // value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   cleannext     [83060-83062] "Clean House" skips what cannot be cleaned now and goes on with the next thing
    //   partyplates   [83063-83065] empty and spoiled dishes no longer keep the host of a party from serving food
    //   mealforawake  [83066-83068] a Sim alone in a sleeping house cooks for one: only Sims who can eat now count
    //   mealforall    [83069-83071] a meal for the family that a Sim picks himself is one the vegetarians can eat, if he knows one
    public static partial class Fixes
    {
        const int kHczNext = 83060, kHczParty = 83063, kHczAwake = 83066, kHczMeal = 83069;
        const BindingFlags kHczAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). HczDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool HczTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void HczDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool HczHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static void ApplyHouseChoices()
        {
            if (ShortcutOn("cleannext"))
                Patch(typeof(Lot), "FindNearestObjectToClean", new Type[] { typeof(Sim), typeof(bool), typeof(bool), typeof(Dictionary<GameObject, int>) }, typeof(HczNextHook), "FindHook", "FindOrig");
            if (ShortcutOn("partyplates"))
            {
                Patch(typeof(Fridge_Prepare.PrepareDefinition), "Test", new Type[] { typeof(Sim), typeof(Fridge), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(HczPrepareHook), "TestHook", "TestOrig");
                Patch(typeof(FutureFoodSynthesizer.SynthesizerServe.ServeDefinition), "Test", new Type[] { typeof(Sim), typeof(FutureFoodSynthesizer), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(HczServeHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("mealforawake"))
            {
                Patch(typeof(Fridge_Have), "ShouldCookFor", new Type[] { typeof(Sim) }, typeof(HczFridgeForHook), "ForHook", "ForOrig");
                Patch(typeof(FutureFoodSynthesizer.SynthesizerOrder), "ShouldCookFor", new Type[] { typeof(Sim) }, typeof(HczSynthForHook), "ForHook", "ForOrig");
            }
            if (ShortcutOn("mealforall"))
                Patch(typeof(Food), "ChooseRecipeRandomly", new Type[] { typeof(Lot), typeof(Sim), typeof(Sim), typeof(bool), typeof(Type), typeof(Recipe.MealQuantity) }, typeof(HczAllHook), "PickHook", "PickOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does somebody count for a meal that a Sim cooks by himself? The cook always does.
        internal static bool HczEats(bool cook, bool human, bool childOrAbove, bool asleep, bool eatsFood) { return cook || human && childOrAbove && !asleep && eatsFood; }

        // Can a vegetarian eat this dish? The variant without meat is made only by a cook who is a vegetarian.
        internal static bool HczMeatless(bool vegetarian, bool hasVariant, bool cookIsVegetarian) { return vegetarian || hasVariant && cookIsVegetarian; }

        // ---- cleannext ---------------------------------------------------------------------------------------------------

        // All that is dirty here and not left out already, nearest first.
        static List<GameObject> HczDirty(Lot lot, Sim actor, Dictionary<GameObject, int> skip)
        {
            List<GameObject> dirty = lot.FindAllObjectsToClean();
            foreach (IBed b in lot.GetObjects<IBed>())
                if (!b.IsMade() && b is GameObject && !dirty.Contains((GameObject)b)) dirty.Add((GameObject)b);
            Vector3 at = actor.Position;
            dirty.RemoveAll(delegate(GameObject o) { int n; return skip.TryGetValue(o, out n) && n > 4; });
            dirty.Sort(delegate(GameObject a, GameObject b) { return (at - a.Position).LengthSqr().CompareTo((at - b.Position).LengthSqr()); });
            return dirty;
        }

        public class HczNextHook
        {
            public InteractionInstance FindHook(Sim actor, bool autonomous, bool ignoreInteractionScoring, Dictionary<GameObject, int> blockCounts)
            {
                InteractionInstance r = FindOrig(actor, autonomous, ignoreInteractionScoring, blockCounts);
                if (r != null || actor == null || blockCounts == null) return r;
                try
                {
                    // EA has looked at the nearest thing only and found no action for it. The same search again without that thing:
                    // the counts are EA's own way to leave something out (more than 4), in a copy for this search only.
                    Dictionary<GameObject, int> skip = new Dictionary<GameObject, int>(blockCounts);
                    foreach (GameObject o in HczDirty((Lot)(object)this, actor, skip))
                    {
                        skip[o] = 5;
                        r = FindOrig(actor, autonomous, ignoreInteractionScoring, skip);
                        if (r != null) break;
                    }
                    if (r == null || !HczTry("cleannext", kHczNext)) return null;
                    PatchCounters()[kHczNext + 1]++;
                    return r;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHczNext + 2]++; }
                return null;
            }
            public InteractionInstance FindOrig(Sim actor, bool autonomous, bool ignoreInteractionScoring, Dictionary<GameObject, int> blockCounts) { return null; }
        }

        // ---- partyplates -------------------------------------------------------------------------------------------------

        // EA has refused; was it only because of dishes without food?
        static bool HczOnlyDishes(Sim a, GameObject target, bool isAutonomous)
        {
            try
            {
                if (!isAutonomous || a == null || target == null || target.LotCurrent == null || !Sims3.Gameplay.Situations.Party.IsHostAtAParty(a)) return false;
                bool any = false;
                foreach (IPreparedFood f in target.LotCurrent.GetObjects<IPreparedFood>())
                {
                    PreparedFood p = f as PreparedFood;
                    if (p == null || p.HasFoodLeft() && !p.IsSpoiled) return false;
                    any = true;
                }
                return any;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHczParty + 2]++; }
            return false;
        }

        public class HczPrepareHook : Fridge_Have.Definition
        {
            public bool TestHook(Sim a, Fridge target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                if (!HczOnlyDishes(a, target, isAutonomous) || !base.Test(a, target, isAutonomous, ref tip) || !HczTry("partyplates", kHczParty)) return false;
                PatchCounters()[kHczParty + 1]++;
                return true;
            }
            public bool TestOrig(Sim a, Fridge target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class HczServeHook : FutureFoodSynthesizer.SynthesizerOrder.Definition
        {
            public bool TestHook(Sim a, FutureFoodSynthesizer target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                if (TestOrig(a, target, isAutonomous, ref tip)) return true;
                if (!HczOnlyDishes(a, target, isAutonomous) || !base.Test(a, target, isAutonomous, ref tip) || !HczTry("partyplates", kHczParty)) return false;
                PatchCounters()[kHczParty + 1]++;
                return true;
            }
            public bool TestOrig(Sim a, FutureFoodSynthesizer target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // ---- mealforawake ------------------------------------------------------------------------------------------------

        // EA counts this Sim for the size of the meal; keep it so?
        static bool HczCount(InteractionInstance i, Sim s)
        {
            try
            {
                Sim cook = i.InstanceActor;
                if (!i.Autonomous || cook == null || cook.Service != null || s == null || s.SimDescription == null || s.Motives == null) return true;
                SimDescription d = s.SimDescription;
                if (HczEats(s == cook, s.IsHuman, d.ChildOrAbove, s.IsSleeping, s.Motives.HasMotive(CommodityKind.Hunger) && !d.IsVampire && !d.IsZombie && !d.IsEP11Bot)) return true;
                if (!HczTry("mealforawake", kHczAwake)) return true;
                PatchCounters()[kHczAwake + 1]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kHczAwake + 2]++; }
            return true;
        }

        public class HczFridgeForHook
        {
            public bool ForHook(Sim sim) { return ForOrig(sim) && HczCount((InteractionInstance)(object)this, sim); }
            public bool ForOrig(Sim sim) { return false; }
        }

        public class HczSynthForHook
        {
            public bool ForHook(Sim sim) { return ForOrig(sim) && HczCount((InteractionInstance)(object)this, sim); }
            public bool ForOrig(Sim sim) { return false; }
        }

        // ---- mealforall --------------------------------------------------------------------------------------------------

        static bool HczOk(Recipe r, bool cookIsVegetarian) { return HczMeatless(r.IsVegetarian, r.HasVegetarianAlternative, cookIsVegetarian); }

        // A dish for everybody instead of EA's pick with meat, null = the pick stands. From EA's own list of what this cook can make
        // here and now for a group, his favourite food first with EA's chance.
        static Recipe HczForAll(Lot lot, Sim cook, Recipe picked)
        {
            bool veg = cook.HasTrait(TraitNames.Vegetarian), guest = false;
            if (picked == null || picked.IsSnack || HczOk(picked, veg)) return null;
            foreach (Sim s in lot.GetSims())
                if (s != null && s != cook && s.IsHuman && s.HasTrait(TraitNames.Vegetarian) && s.SimDescription.ChildOrAbove && !s.IsSleeping && s.SimDescription.IsHuman && (s.Household == cook.Household || s.IsGreetedOnLot(lot))) { guest = true; break; }
            if (!guest) return null;
            List<Recipe> can = Food.GetAvailableRecipes(lot, cook, true, cook.IsSelectable, !lot.IsCommunityLot, Recipe.MealQuantity.Group, Food.LotHasUsableCounter(lot), Food.LotHasUsableStove(lot), Food.LotHasUsableMicrowave(lot), Food.LotHasUsableGrill(lot), true);
            can.RemoveAll(delegate(Recipe r) { return r == null || r.IsPetFood || !r.CanMakeGroupServing || !HczOk(r, veg); });
            if (can.Count == 0) return null;
            if (picked.Favorite == cook.SimDescription.FavoriteFood && picked.Favorite != FavoriteFoodType.None)
                foreach (Recipe r in can) if (r.Favorite == picked.Favorite) return r;
            return RandomUtil.GetRandomObjectFromList(can);
        }

        public class HczAllHook
        {
            public static Recipe PickHook(Lot lotToCookOn, Sim cook, Sim simToCookFor, bool isAutonomous, Type objectTypeFilter, Recipe.MealQuantity quantity)
            {
                Recipe r = PickOrig(lotToCookOn, cook, simToCookFor, isAutonomous, objectTypeFilter, quantity);
                try
                {
                    if (!isAutonomous || quantity != Recipe.MealQuantity.Group || lotToCookOn == null || cook == null || cook != simToCookFor || cook.Service != null || !cook.IsHuman || objectTypeFilter != null) return r;
                    Recipe all = HczForAll(lotToCookOn, cook, r);
                    if (all == null || !HczTry("mealforall", kHczMeal)) return r;
                    PatchCounters()[kHczMeal + 1]++;
                    return all;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHczMeal + 2]++; }
                return r;
            }
            public static Recipe PickOrig(Lot lotToCookOn, Sim cook, Sim simToCookFor, bool isAutonomous, Type objectTypeFilter, Recipe.MealQuantity quantity) { return null; }
        }
    }
}
