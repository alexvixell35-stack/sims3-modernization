using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Coffee bars, coffee machines and the festival stand (docs/12267). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   baristapays     [115643-115645] ON  a drink ordered by a click on the bar costs the price its menu row shows
    //   standemptytype  [115646-115648] ON  the own choice at a food stand draws only kinds of food that are on the menu now
    //   baristacancel   [115649-115651] ON  an order at the coffee bar cancelled while it is served is not paid
    //   coffeenorecipe  [115652-115654] ON  coffee from the machine always has a recipe, so the cup can get empty
    public static partial class Fixes
    {
        const int kCfsPays = 115643, kCfsStand = 115646, kCfsCancel = 115649, kCfsRecipe = 115652;
        const BindingFlags kCfsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static FieldInfo sCfsRowDrink;     // BuyDrink.Definition.mDrink: the clicked row, with the price it showed
        static FieldInfo sCfsMachineDrink; // MakeHotBeverage.Definition.Drink
        static readonly FieldInfo sCfsCost = typeof(BaristaBar).GetField("kCostOfSnack", kCfsAll);
        static readonly FieldInfo sCfsDevLess = typeof(BaristaBar).GetField("kGameDevDiscount", kCfsAll);
        static readonly FieldInfo sCfsDevLevel = typeof(BaristaBar).GetField("kGameDevCareerLevelForDiscount", kCfsAll);
        static Type sCfsPlain;             // MakeHotBeverage.Definition itself, not the "try something else" rows built on it
        static readonly Dictionary<Sim, int> sCfsPrice = new Dictionary<Sim, int>();  // customer -> shown price, from the click on the bar until the order starts

        // Counts only "would" while the switch is off.
        static bool CfsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CfsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CfsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        // simler90's core has its own two order methods: no cancel test behind the payment, so nothing is lost there and nothing may be
        // paid back. He also gives BuyDrinkFromBar a Cleanup of its own, which EA's class does not have: that tells the two apart.
        // His order charges the price in the definition as EA's does, so baristapays works on both.
        static bool sCfsEaOrder;
        static bool CfsEaOrder()
        {
            return typeof(BaristaBar.BuyDrinkFromBar).GetMethod("Cleanup", kCfsAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null) == null;
        }

        static void ApplyCoffeeStand()
        {
            bool pays = ShortcutOn("baristapays");
            if (pays)
            {
                Type buy = typeof(BaristaBar).GetNestedType("BuyDrink", kCfsAll);
                Type row = buy == null ? null : buy.GetNestedType("Definition", kCfsAll);
                sCfsRowDrink = row == null ? null : row.GetField("mDrink", kCfsAll);
                pays = CfsHave("baristapays", sCfsRowDrink, "BaristaBar.BuyDrink.Definition.mDrink");
                if (pays) Patch(buy, "Run", Type.EmptyTypes, typeof(CfsClickHook), "ClickHook", "ClickOrig");
            }
            sCfsEaOrder = CfsEaOrder();
            if (!sCfsEaOrder && ShortcutOn("baristacancel"))
                AppliedLog().Add("baristacancel: BaristaBar.BuyDrinkFromBar is not EA's (simler90's core drinks and eats on after a cancel): stands down");
            if (pays || (sCfsEaOrder && ShortcutOn("baristacancel")))
                Patch(typeof(BaristaBar.BuyDrinkFromBar), "Run", Type.EmptyTypes, typeof(CfsDrinkHook), "DrinkHook", "DrinkOrig");
            if (sCfsEaOrder && ShortcutOn("baristacancel") && CfsHave("baristacancel", sCfsCost, "BaristaBar.kCostOfSnack") && CfsHave("baristacancel", sCfsDevLess, "kGameDevDiscount") && CfsHave("baristacancel", sCfsDevLevel, "kGameDevCareerLevelForDiscount"))
                Patch(typeof(BaristaBar.BuySnackFromBar), "Run", Type.EmptyTypes, typeof(CfsSnackHook), "SnackHook", "SnackOrig");
            if (ShortcutOn("standemptytype"))
                Patch(typeof(BaseFoodStand), "GetAutonomousFoodType", new Type[] { typeof(Sim) }, typeof(CfsKindHook), "KindHook", "KindOrig");
            if (ShortcutOn("coffeenorecipe"))
            {
                Type make = typeof(HotBeverageMachine).GetNestedType("MakeHotBeverage", kCfsAll);
                sCfsPlain = make == null ? null : make.GetNestedType("Definition", kCfsAll);
                sCfsMachineDrink = sCfsPlain == null ? null : sCfsPlain.GetField("Drink", kCfsAll);
                if (CfsHave("coffeenorecipe", sCfsMachineDrink, "HotBeverageMachine.MakeHotBeverage.Definition.Drink"))
                    Patch(make, "Run", Type.EmptyTypes, typeof(CfsCoffeeHook), "CoffeeHook", "CoffeeOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The weights of the kinds that are on the menu; null when nothing with a weight is left (EA's draw stands then).
        internal static float[] CfsWeights(float[] weights, bool[] onMenu)
        {
            float[] w = new float[weights.Length];
            bool any = false;
            for (int i = 0; i < w.Length; i++)
                if (i < onMenu.Length && onMenu[i] && weights[i] > 0f) { w[i] = weights[i]; any = true; }
            return any ? w : null;
        }

        // Paid and broken off: the only way EA's order ends with "no" after it was served is its cancel test behind the payment.
        internal static bool CfsPaidForNothing(bool done, bool customer, bool served, bool cancelled) { return !done && customer && served && cancelled; }

        // ---- baristapays -------------------------------------------------------------------------------------------------

        public class CfsClickHook
        {
            public bool ClickHook()
            {
                Sim a = null;
                try
                {
                    InteractionInstance it = (InteractionInstance)(object)this;
                    // Only what the player ordered: an own choice is drawn after the price was worked out, nobody saw a price for it.
                    if (!it.Autonomous && !it.AutoSolve && it.InstanceActor != null && it.InstanceActor.IsSelectable)
                    {
                        int price = ((BaristaBar.DrinkInfo)sCfsRowDrink.GetValue(it.InteractionDefinition)).mDrinkCost;
                        if (price > 0 && CfsTry("baristapays", kCfsPays)) { a = it.InstanceActor; sCfsPrice[a] = price; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCfsPays + 2]++; }
                if (a == null) return ClickOrig();
                try { return ClickOrig(); }
                finally { sCfsPrice.Remove(a); }
            }
            public bool ClickOrig() { return false; }
        }

        // The definition was made for this one order, so the price can be written into it.
        static void CfsSetPrice(BaristaBar.BuyDrinkFromBar it)
        {
            int price;
            if (!it.IsMaster || sCfsPrice.Count == 0 || it.Actor == null || !sCfsPrice.TryGetValue(it.Actor, out price)) return;
            sCfsPrice.Remove(it.Actor);
            BaristaBar.BuyDrinkFromBar.Definition d = it.InteractionDefinition as BaristaBar.BuyDrinkFromBar.Definition;
            if (d == null || d.mDrink.mDrinkCost != 0) return;
            d.mDrink.mDrinkCost = price;
            CfsDone(d.DrinkChosen.mDrinkCost == price, kCfsPays);
        }

        // ---- baristacancel -----------------------------------------------------------------------------------------------

        static bool CfsCancelled(InteractionInstance it, bool master, bool done)
        {
            Sim a = it.InstanceActor;
            return sCfsEaOrder && a != null && !a.HasBeenDestroyed && a.IsSelectable && CfsPaidForNothing(done, master, it.StandardEntryCalled, a.HasExitReason(ExitReason.CancelExternal));
        }

        static void CfsPayBack(Sim a, int price)
        {
            if (price <= 0 || !CfsTry("baristacancel", kCfsCancel)) return;
            int funds = a.FamilyFunds;
            a.ModifyFunds(price);
            CfsDone(a.FamilyFunds == funds + price, kCfsCancel);
        }

        public class CfsDrinkHook
        {
            public bool DrinkHook()
            {
                BaristaBar.BuyDrinkFromBar it = (BaristaBar.BuyDrinkFromBar)(object)this;
                try { CfsSetPrice(it); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCfsPays + 2]++; }
                bool done = DrinkOrig();
                try
                {
                    // The cup needs nothing: EA destroys it when he puts it down.
                    if (!done && CfsCancelled(it, it.IsMaster, done)) CfsPayBack(it.Actor, ((BaristaBar.BuyDrinkFromBar.Definition)it.InteractionDefinition).DrinkChosen.mDrinkCost);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCfsCancel + 2]++; }
                return done;
            }
            public bool DrinkOrig() { return false; }
        }

        // The price EA's own order works out for this Sim (kCostOfSnack, less for a game developer).
        static int CfsSnackPrice(Sim a)
        {
            int price = (int)sCfsCost.GetValue(null);
            if (a.CareerManager != null && a.CareerManager.Occupation is Sims3.Gameplay.Careers.GameDeveloperCareer && a.CareerManager.Occupation.Level >= (int)sCfsDevLevel.GetValue(null))
                price -= (int)((float)price * (float)sCfsDevLess.GetValue(null));
            return price;
        }

        public class CfsSnackHook
        {
            public bool SnackHook()
            {
                bool done = SnackOrig();
                try
                {
                    BaristaBar.BuySnackFromBar it = (BaristaBar.BuySnackFromBar)(object)this;
                    if (done || !CfsCancelled(it, it.IsMaster, done)) return done;
                    Sim a = it.Actor;
                    CfsPayBack(a, CfsSnackPrice(a));
                    GameObject held = a.GetObjectInRightHand();
                    if (!ShortcutOn("baristacancel") || !(held is IRemovableFromFridgeAsInitialRecipeStep)) return done;
                    // Not paid, so not his: taken away as EA does it where eating can't go on.
                    if (a.CarryStateMachine != null) CarrySystem.ExitCarry(a);
                    if (!held.HasBeenDestroyed) held.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCfsCancel + 2]++; }
                return done;
            }
            public bool SnackOrig() { return false; }
        }

        // ---- standemptytype ----------------------------------------------------------------------------------------------

        public class CfsKindHook
        {
            public BaseFoodStand.FoodType KindHook(Sim s)
            {
                BaseFoodStand.FoodType kind = KindOrig(s);
                try
                {
                    BaseFoodStand stand = (BaseFoodStand)(object)this;
                    if (stand.GetAvailibleFoodGuids(kind, s).Count > 0) return kind;
                    if (s.Motives.GetMotiveValue(Sims3.Gameplay.Autonomy.CommodityKind.Hunger) < stand.HungerToDisallowDrinks) return kind;  // very hungry: EA wants food and nothing else
                    float[] ea = stand.AutonomousFoodTypeWeights;
                    bool[] menu = new bool[ea.Length];
                    for (int i = 0; i < menu.Length; i++) menu[i] = stand.GetAvailibleFoodGuids((BaseFoodStand.FoodType)i, s).Count > 0;
                    float[] w = CfsWeights(ea, menu);
                    if (w == null || !CfsTry("standemptytype", kCfsStand)) return kind;
                    BaseFoodStand.FoodType again = (BaseFoodStand.FoodType)RandomUtil.GetWeightedIndex(w);
                    CfsDone(stand.GetAvailibleFoodGuids(again, s).Count > 0, kCfsStand);
                    return again;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCfsStand + 2]++; }
                return kind;
            }
            public BaseFoodStand.FoodType KindOrig(Sim s) { return BaseFoodStand.FoodType.None; }
        }

        // ---- coffeenorecipe ----------------------------------------------------------------------------------------------

        public class CfsCoffeeHook
        {
            public bool CoffeeHook()
            {
                try
                {
                    InteractionInstance it = (InteractionInstance)(object)this;
                    InteractionDefinition d = it.InteractionDefinition;
                    if (d != null && d.GetType() == sCfsPlain && it.InstanceActor != null && sCfsMachineDrink.GetValue(d) == null && CfsTry("coffeenorecipe", kCfsRecipe))
                    {
                        // What EA does when the row is named: this Sim's favourite.
                        sCfsMachineDrink.SetValue(d, HotBeverageMachine.GetFavoriteDrink(it.InstanceActor.SimDescription));
                        CfsDone(sCfsMachineDrink.GetValue(d) != null, kCfsRecipe);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCfsRecipe + 2]++; }
                return CoffeeOrig();
            }
            public bool CoffeeOrig() { return false; }
        }
    }
}
