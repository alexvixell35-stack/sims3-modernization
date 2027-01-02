using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.Environment.Mimics;
using Sims3.Gameplay.Objects.Fireplaces;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // docs/12752, four times the game draws something without looking at who gets it. Each ON by default. No tuning change, nothing new in a save.
    // garlicpick: the public fire pit (FirePitCommunity.RoastCommunityLot.Run) draws 1 to 3 foods, one of the seven is garlic. Roast.RunInternal gets the list before anything
    //   is on the skewer: for a vampire garlic is changed there for another draw. At a coffee bar the three orders draw the drink in ConfigureInteraction when the game chooses:
    //   if a vampire drew the garlic one, EA's own draw runs again. EA writes the draw into an order definition that all Sims share and reads it only after the walk, so the next Sim's
    //   garlic would become his: such an order gets its own copy of the definition first. What the player picks by name never comes through a draw.
    // promfree: Phone.FindCallParticipants asks EA's list of possible callers (Call.GetAppropriateCallers). While it looks for a prom call, teens with a partner or a romance with
    //   somebody else, and teens who cannot fancy this one (her own partner or love always may), are left off that list: EA's own conditions for its prom couples (PromSituation.GetDateOrRandomRomanticInterestForSim).
    //   The list is asked by EA's body and by the one of promrelated (PromRelated.cs), so both work.
    // moochfood: Recipe.CreateRandomSnackAndPutInInventory draws any snack. One that this Sim cannot eat goes, and one of the others is drawn.
    // butlertaste: Food.ChooseRecipeRandomly looks at the taste of one Sim, and for a butler or babysitter that is mostly himself. Here a dish without meat is chosen while a
    //   vegetarian of the household is hungry. In practice that is the butler: EA gives a babysitter no cooking skill, and without it she only makes snacks.
    public static partial class Fixes
    {
        const int kPttGarlic = 124930, kPttProm = 124940, kPttMooch = 124950, kPttButler = 124960;  // each: would / done / errors
        static readonly Type sPttPublic = typeof(FirePitCommunity).GetNestedType("RoastCommunityLot", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sPttBuy = typeof(BaristaBar).GetNestedType("BuyDrink", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sPttFoods = sPttPublic == null ? null : sPttPublic.GetField("kRoastableIngredients", kStaticAll), sPttPicks = sPttPublic == null ? null : sPttPublic.GetField("mIngredients", kInstAll);
        static readonly Type sPttCallType = typeof(Phone).GetNestedType("RandomCallType", BindingFlags.Public | BindingFlags.NonPublic);
        const int kPttAskToProm = 4;  // Phone.RandomCallType.kAskToProm (a private enum)
        static readonly MethodInfo sPttCopy = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sPttPairOrder = typeof(InteractionObjectPair).GetField("mInteraction", kInstAll);
        static bool sPttAsking;  // true while a caller for a prom is looked for; nothing in between can yield

        static bool PttVampire(Sim s) { return s != null && s.SimDescription != null && s.SimDescription.IsVampire; }

        // ---- garlicpick ----

        static void ApplyGarlicPick()
        {
            if (sPttFoods == null || sPttPicks == null) AppliedLog().Add("garlicpick: not found: FirePitCommunity.RoastCommunityLot");
            else Patch(typeof(FirePit.Roast), "RunInternal", new Type[] { typeof(List<object>) }, typeof(PttRoastHook), "RoastHook", "RoastOrig");
            if (sPttCopy == null || sPttPairOrder == null) AppliedLog().Add("garlicpick: not found: InteractionObjectPair.mInteraction, orders at a coffee bar stay shared");
            Patch(typeof(BaristaBar.MakeDrink), "ConfigureInteraction", Type.EmptyTypes, typeof(PttMakeHook), "MakeHook", "MakeOrig");
            Patch(typeof(BaristaBar.BuyDrinkFromBar), "ConfigureInteraction", Type.EmptyTypes, typeof(PttServeHook), "ServeHook", "ServeOrig");
            if (sPttBuy == null) AppliedLog().Add("garlicpick: not found: BaristaBar.BuyDrink");
            else Patch(sPttBuy, "ConfigureInteraction", Type.EmptyTypes, typeof(PttBuyHook), "BuyHook", "BuyOrig");
        }

        // Only the public pit: at every other one the player chose the food.
        static void PttRoast(FirePit.Roast order, List<object> food)
        {
            int[] c = PatchCounters();
            try
            {
                if (food == null || order.GetType() != sPttPublic || !PttVampire(order.Actor)) return;
                bool has = false;
                foreach (object o in food) if (o is Ingredient && ((Ingredient)o).Key == "Garlic") has = true;
                if (!has) return;
                if (!ShortcutOn("garlicpick")) { c[kPttGarlic]++; return; }
                List<IngredientData> rest = new List<IngredientData>();
                IngredientData data;
                foreach (string key in (string[])sPttFoods.GetValue(null))
                    if (key != "Garlic" && IngredientData.NameToDataMap.TryGetValue(key, out data)) rest.Add(data);
                if (rest.Count == 0) return;
                List<Ingredient> own = (List<Ingredient>)sPttPicks.GetValue(order);  // what Cleanup takes away
                for (int i = 0; i < food.Count; i++)
                {
                    Ingredient old = food[i] as Ingredient;
                    if (old == null || old.Key != "Garlic") continue;
                    Ingredient fresh = Ingredient.Create(RandomUtil.GetRandomObjectFromList(rest));
                    if (fresh == null) continue;
                    food[i] = fresh;
                    own.Remove(old);
                    own.Add(fresh);
                    old.Destroy();
                }
                c[kPttGarlic + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPttGarlic + 2]++; }
        }

        // The game draws the drink of this order: it gets its own copy of the definition, or the next Sim's draw would become his too. The pair is copied whole, so its callbacks and tuning stay.
        static void PttOwn(InteractionInstance i)
        {
            try
            {
                InteractionObjectPair shared = i.InteractionObjectPair;
                if (!(i.Autonomous || i.AutoSolve) || shared == null || shared.InteractionDefinition == null || sPttCopy == null || sPttPairOrder == null || !ShortcutOn("garlicpick")) return;
                InteractionObjectPair own = (InteractionObjectPair)sPttCopy.Invoke(shared, null);
                sPttPairOrder.SetValue(own, sPttCopy.Invoke(shared.InteractionDefinition, null));
                i.InteractionObjectPair = own;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPttGarlic + 2]++; }
        }

        // Did the game draw the garlic drink for a vampire? Asked after each draw; n stops it when a bar has nothing else.
        static bool PttGarlic(InteractionInstance i, Sim who, string ingredient, int n)
        {
            if (ingredient != "Garlic" || !(i.Autonomous || i.AutoSolve) || !PttVampire(who)) return false;
            int[] c = PatchCounters();
            if (!ShortcutOn("garlicpick")) { if (n == 0) c[kPttGarlic]++; return false; }
            if (n == 0) c[kPttGarlic + 1]++;
            return n < 20;
        }

        static string PttDrink(InteractionInstance i)
        {
            try
            {
                FieldInfo f = i.InteractionDefinition.GetType().GetField("mDrink", kInstAll);
                return f == null ? null : ((BaristaBar.DrinkInfo)f.GetValue(i.InteractionDefinition)).mDrinkIngredientName;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPttGarlic + 2]++; return null; }
        }

        public class PttRoastHook
        {
            public bool RoastHook(List<object> food) { PttRoast((FirePit.Roast)(object)this, food); return RoastOrig(food); }
            public bool RoastOrig(List<object> food) { return false; } // receives FirePit.Roast.RunInternal(List<object>)
        }

        public class PttMakeHook
        {
            public void MakeHook()
            {
                InteractionInstance me = (InteractionInstance)(object)this;
                PttOwn(me);
                MakeOrig();
                for (int n = 0; PttGarlic(me, me.InstanceActor, PttDrink(me), n); n++) MakeOrig();
            }
            public void MakeOrig() { } // receives BaristaBar.MakeDrink.ConfigureInteraction
        }

        public class PttServeHook
        {
            public void ServeHook()
            {
                InteractionInstance me = (InteractionInstance)(object)this;
                PttOwn(me);
                ServeOrig();
                for (int n = 0; PttGarlic(me, me.InstanceActor, PttDrink(me), n); n++) ServeOrig();
            }
            public void ServeOrig() { } // receives BaristaBar.BuyDrinkFromBar.ConfigureInteraction
        }

        public class PttBuyHook
        {
            public void BuyHook()
            {
                InteractionInstance me = (InteractionInstance)(object)this;
                PttOwn(me);
                BuyOrig();
                for (int n = 0; PttGarlic(me, me.InstanceActor, PttDrink(me), n); n++) BuyOrig();
            }
            public void BuyOrig() { } // receives BaristaBar.BuyDrink.ConfigureInteraction
        }

        // ---- promfree ----

        static void ApplyPromFree()
        {
            if (sPttCallType == null || Convert.ToInt32(Enum.Parse(sPttCallType, "kAskToProm")) != kPttAskToProm) { AppliedLog().Add("promfree: not found: Phone.RandomCallType.kAskToProm"); return; }
            Patch(typeof(Phone), "FindCallParticipants", typeof(PttAskHook), "AskHook", "AskOrig");
            Patch(typeof(Phone.Call), "GetAppropriateCallers", typeof(PttCallersHook), "CallersHook", "CallersOrig");
        }

        // A caller for the prom: no partner and no romance but with the one who is called, and somebody who can fancy her. Her own partner or love is not asked about his preference.
        static bool PttFree(SimDescription caller, SimDescription called)
        {
            if (caller.Partner != null && caller.Partner != called) return false;
            if (!caller.CanHaveRomanceWith(called)) return false;
            Relationship ours = Relationship.Get(caller, called, false);
            if (caller.Partner != called && (ours == null || !ours.AreRomantic()) && !caller.CheckAutonomousGenderPreference(called)) return false;
            foreach (Relationship r in Relationship.Get(caller))
                if (r.AreRomantic() && r.GetOtherSimDescription(caller) != called) return false;
            return true;
        }

        static ArrayList PttCallers(Sim called, ArrayList all)
        {
            int[] c = PatchCounters();
            try
            {
                if (all == null || called == null || all.Count == 0 || !PromSituation.IsGoingToProm(called) || PromSituation.HasPromDate(called)) return all;
                ArrayList free = new ArrayList();
                int off = 0;
                foreach (object o in all)
                {
                    SimDescription d = o as SimDescription;
                    if (d != null && PromSituation.IsGoingToProm(d) && !PttFree(d, called.SimDescription)) off++;
                    else free.Add(o);
                }
                if (off == 0) return all;
                if (!ShortcutOn("promfree")) { c[kPttProm] += off; return all; }
                c[kPttProm + 1] += off;
                return free;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPttProm + 2]++; return all; }
        }

        public class PttAskHook
        {
            public static bool AskHook(float minLtr, out Sim callee, out SimDescription caller, int callType)
            {
                bool before = sPttAsking;
                sPttAsking = callType == kPttAskToProm;
                try { return AskOrig(minLtr, out callee, out caller, callType); }
                finally { sPttAsking = before; }
            }
            public static bool AskOrig(float minLtr, out Sim callee, out SimDescription caller, int callType) { callee = null; caller = null; return false; } // receives Phone.FindCallParticipants
        }

        public class PttCallersHook
        {
            public static ArrayList CallersHook(Sim actor, float ltrThreshold, bool forBoardingSchoolCall)
            {
                ArrayList all = CallersOrig(actor, ltrThreshold, forBoardingSchoolCall);
                return sPttAsking ? PttCallers(actor, all) : all;
            }
            public static ArrayList CallersOrig(Sim actor, float ltrThreshold, bool forBoardingSchoolCall) { return null; } // receives Phone.Call.GetAppropriateCallers
        }

        // ---- moochfood ----

        static void ApplyMoochFood()
        {
            Patch(typeof(Recipe), "CreateRandomSnackAndPutInInventory", new Type[] { typeof(Sim) }, typeof(PttMoochHook), "SnackHook", "SnackOrig");
        }

        // EA's rules of the fridge (Food.ChooseRecipeRandomly, MiniFridge) and of eating (Eat.Test).
        static bool PttCanEat(Sim s, Recipe r)
        {
            SimDescription d = s.SimDescription;
            switch (r.Key)
            {
                case "VampireJuice": case "VampireJuiceEP7": return d.IsVampire;
                case "BrainFreeze": return d.IsZombie;
            }
            return !r.AdultOnly || !d.TeenOrBelow && !d.IsPregnant;
        }

        static IFoodContainer PttMooch(Sim s, IFoodContainer got)
        {
            int[] c = PatchCounters();
            try
            {
                IEdible food = got as IEdible;
                if (s == null || food == null || food.Recipe == null || PttCanEat(s, food.Recipe)) return got;
                if (!ShortcutOn("moochfood")) { c[kPttMooch]++; return got; }
                List<Recipe> can = new List<Recipe>();
                foreach (Recipe r in Recipe.Snacks) if (r.Key != "Juice" && r.Key != "IceCream" && PttCanEat(s, r)) can.Add(r);
                if (can.Count == 0) return got;
                IFoodContainer other = Recipe.CreateRandomFoodAndPutInInventory(s, can);
                if (other == null) { c[kPttMooch + 2]++; return got; }
                bool held = s.Inventory.Contains(got);
                if (held) s.Inventory.RemoveByForce(got);
                if (held || !s.IsNPC) got.Destroy();  // for a Sim nobody plays the inventory has destroyed it already
                c[kPttMooch + 1]++;
                return other;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPttMooch + 2]++; return got; }
        }

        public class PttMoochHook
        {
            public static IFoodContainer SnackHook(Sim sim) { return PttMooch(sim, SnackOrig(sim)); }
            public static IFoodContainer SnackOrig(Sim sim) { return null; } // receives Recipe.CreateRandomSnackAndPutInInventory(Sim)
        }

        // ---- butlertaste ----

        static void ApplyButlerTaste()
        {
            Patch(typeof(Food), "ChooseRecipeRandomly", new Type[] { typeof(Lot), typeof(Sim), typeof(Sim), typeof(bool), typeof(Type), typeof(Recipe.MealQuantity) }, typeof(PttDishHook), "DishHook", "DishOrig");
        }

        static bool PttServes(Sim cook)
        {
            return cook != null && cook.SimDescription != null && !cook.IsSelectable && (cook.SimDescription.Service is Butler || cook.SimDescription.Service is Babysitter || cook.SimDescription.IsBonehilda);
        }

        // A hungry vegetarian of the household (the children of a daycare count, as for EA) on the lot.
        static Sim PttEater(Lot lot, Sim cook)
        {
            if (lot == null || lot.Household == null) return null;
            foreach (Sim s in Babysitter.GetExtendedHouseholdSims(lot))
                if (s != null && s != cook && s.IsHuman && s.LotCurrent == lot && !s.SimDescription.ToddlerOrBelow && !s.SimDescription.IsVampire && s.HasTrait(TraitNames.Vegetarian) && s.Motives.IsHungry()) return s;
            return null;
        }

        // The variant without meat is made only by a cook who is a vegetarian (Food.GetInterestInPreparedFood).
        static bool PttNoMeat(Recipe r, Sim cook) { return !r.IsPetFood && (r.IsVegetarian || r.HasVegetarianAlternative && cook.HasTrait(TraitNames.Vegetarian)); }

        // What this cook can make here and now without meat, asked with EA's own question.
        static List<Recipe> PttGreens(Lot lot, Sim cook, Recipe.MealQuantity quantity)
        {
            List<Recipe> green = new List<Recipe>();
            foreach (Recipe r in Food.GetAvailableRecipes(lot, cook, true, cook.IsSelectable, !lot.IsCommunityLot, quantity, Food.LotHasUsableCounter(lot), Food.LotHasUsableStove(lot), Food.LotHasUsableMicrowave(lot), Food.LotHasUsableGrill(lot), true))
                if (PttNoMeat(r, cook)) green.Add(r);
            return green;
        }

        // EA's pick, or a dish without meat when a vegetarian is hungry and the cook can make one.
        static Recipe PttDish(Lot lot, Sim cook, bool autonomous, Type kind, Recipe.MealQuantity quantity, Recipe own)
        {
            int[] c = PatchCounters();
            try
            {
                if (own == null || !autonomous || kind != null && kind != typeof(Fridge) || !PttServes(cook) || PttNoMeat(own, cook) || PttEater(lot, cook) == null) return own;
                List<Recipe> green = PttGreens(lot, cook, quantity);
                if (green.Count == 0) return own;
                if (!ShortcutOn("butlertaste")) { c[kPttButler]++; return own; }
                c[kPttButler + 1]++;
                return RandomUtil.GetRandomObjectFromList(green);
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kPttButler + 2]++; return own; }
        }

        public class PttDishHook
        {
            public static Recipe DishHook(Lot lot, Sim cook, Sim simToCookFor, bool autonomous, Type kind, Recipe.MealQuantity quantity)
            {
                return PttDish(lot, cook, autonomous, kind, quantity, DishOrig(lot, cook, simToCookFor, autonomous, kind, quantity));
            }
            public static Recipe DishOrig(Lot lot, Sim cook, Sim simToCookFor, bool autonomous, Type kind, Recipe.MealQuantity quantity) { return null; } // receives Food.ChooseRecipeRandomly (six arguments)
        }
    }
}
