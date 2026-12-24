using System;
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
    //   standemptytype  [115646-115648] ON  the own choice at a food stand draws only kinds of food that are on the menu now
    //   baristacancel   [115649-115651] ON  an order at the coffee bar cancelled while it is served is not paid
    //   coffeenorecipe  [115652-115654] ON  coffee from the machine always has a recipe, so the cup can get empty
    public static partial class Fixes
    {
        const int kCofsStand = 115646, kCofsCancel = 115649, kCofsRecipe = 115652;
        const BindingFlags kCofsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static FieldInfo sCofsMachineDrink; // MakeHotBeverage.Definition.Drink
        static readonly FieldInfo sCofsCost = typeof(BaristaBar).GetField("kCostOfSnack", kCofsAll);
        static readonly FieldInfo sCofsDevLess = typeof(BaristaBar).GetField("kGameDevDiscount", kCofsAll);
        static readonly FieldInfo sCofsDevLevel = typeof(BaristaBar).GetField("kGameDevCareerLevelForDiscount", kCofsAll);
        static Type sCofsPlain;             // MakeHotBeverage.Definition itself, not the "try something else" rows built on it

        // Counts only "would" while the switch is off.
        static bool CofsTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void CofsDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool CofsHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }

        // simler90's core has its own two order methods: no cancel test behind the payment, so nothing is lost there and nothing may be
        // paid back. He also gives BuyDrinkFromBar a Cleanup of its own, which EA's class does not have: that tells the two apart.
        static bool sCofsEaOrder;
        static bool CofsEaOrder()
        {
            return typeof(BaristaBar.BuyDrinkFromBar).GetMethod("Cleanup", kCofsAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null) == null;
        }

        static void ApplyCoffeeStand()
        {
            sCofsEaOrder = CofsEaOrder();
            if (!sCofsEaOrder && ShortcutOn("baristacancel"))
                AppliedLog().Add("baristacancel: BaristaBar.BuyDrinkFromBar is not EA's (simler90's core drinks and eats on after a cancel): stands down");
            if (sCofsEaOrder && ShortcutOn("baristacancel"))
                Patch(typeof(BaristaBar.BuyDrinkFromBar), "Run", Type.EmptyTypes, typeof(CofsDrinkHook), "DrinkHook", "DrinkOrig");
            if (sCofsEaOrder && ShortcutOn("baristacancel") && CofsHave("baristacancel", sCofsCost, "BaristaBar.kCostOfSnack") && CofsHave("baristacancel", sCofsDevLess, "kGameDevDiscount") && CofsHave("baristacancel", sCofsDevLevel, "kGameDevCareerLevelForDiscount"))
                Patch(typeof(BaristaBar.BuySnackFromBar), "Run", Type.EmptyTypes, typeof(CofsSnackHook), "SnackHook", "SnackOrig");
            if (ShortcutOn("standemptytype"))
                Patch(typeof(BaseFoodStand), "GetAutonomousFoodType", new Type[] { typeof(Sim) }, typeof(CofsKindHook), "KindHook", "KindOrig");
            if (ShortcutOn("coffeenorecipe"))
            {
                Type make = typeof(HotBeverageMachine).GetNestedType("MakeHotBeverage", kCofsAll);
                sCofsPlain = make == null ? null : make.GetNestedType("Definition", kCofsAll);
                sCofsMachineDrink = sCofsPlain == null ? null : sCofsPlain.GetField("Drink", kCofsAll);
                if (CofsHave("coffeenorecipe", sCofsMachineDrink, "HotBeverageMachine.MakeHotBeverage.Definition.Drink"))
                    Patch(make, "Run", Type.EmptyTypes, typeof(CofsCoffeeHook), "CoffeeHook", "CoffeeOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The weights of the kinds that are on the menu; null when nothing with a weight is left (EA's draw stands then).
        internal static float[] CofsWeights(float[] weights, bool[] onMenu)
        {
            float[] w = new float[weights.Length];
            bool any = false;
            for (int i = 0; i < w.Length; i++)
                if (i < onMenu.Length && onMenu[i] && weights[i] > 0f) { w[i] = weights[i]; any = true; }
            return any ? w : null;
        }

        // Paid and broken off: the only way EA's order ends with "no" after it was served is its cancel test behind the payment.
        internal static bool CofsPaidForNothing(bool done, bool customer, bool served, bool cancelled) { return !done && customer && served && cancelled; }

        // ---- baristacancel -----------------------------------------------------------------------------------------------

        static bool CofsCancelled(InteractionInstance it, bool master, bool done)
        {
            Sim a = it.InstanceActor;
            return sCofsEaOrder && a != null && !a.HasBeenDestroyed && a.IsSelectable && CofsPaidForNothing(done, master, it.StandardEntryCalled, a.HasExitReason(ExitReason.CancelExternal));
        }

        static void CofsPayBack(Sim a, int price)
        {
            if (price <= 0 || !CofsTry("baristacancel", kCofsCancel)) return;
            int funds = a.FamilyFunds;
            a.ModifyFunds(price);
            CofsDone(a.FamilyFunds == funds + price, kCofsCancel);
        }

        public class CofsDrinkHook
        {
            public bool DrinkHook()
            {
                BaristaBar.BuyDrinkFromBar it = (BaristaBar.BuyDrinkFromBar)(object)this;
                bool done = DrinkOrig();
                try
                {
                    // The cup needs nothing: EA destroys it when he puts it down.
                    if (!done && CofsCancelled(it, it.IsMaster, done)) CofsPayBack(it.Actor, ((BaristaBar.BuyDrinkFromBar.Definition)it.InteractionDefinition).DrinkChosen.mDrinkCost);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCofsCancel + 2]++; }
                return done;
            }
            public bool DrinkOrig() { return false; }
        }

        // The price EA's own order works out for this Sim (kCostOfSnack, less for a game developer).
        static int CofsSnackPrice(Sim a)
        {
            int price = (int)sCofsCost.GetValue(null);
            if (a.CareerManager != null && a.CareerManager.Occupation is Sims3.Gameplay.Careers.GameDeveloperCareer && a.CareerManager.Occupation.Level >= (int)sCofsDevLevel.GetValue(null))
                price -= (int)((float)price * (float)sCofsDevLess.GetValue(null));
            return price;
        }

        public class CofsSnackHook
        {
            public bool SnackHook()
            {
                bool done = SnackOrig();
                try
                {
                    BaristaBar.BuySnackFromBar it = (BaristaBar.BuySnackFromBar)(object)this;
                    if (done || !CofsCancelled(it, it.IsMaster, done)) return done;
                    Sim a = it.Actor;
                    CofsPayBack(a, CofsSnackPrice(a));
                    GameObject held = a.GetObjectInRightHand();
                    if (!ShortcutOn("baristacancel") || !(held is IRemovableFromFridgeAsInitialRecipeStep)) return done;
                    // Not paid, so not his: taken away as EA does it where eating can't go on.
                    if (a.CarryStateMachine != null) CarrySystem.ExitCarry(a);
                    if (!held.HasBeenDestroyed) held.Destroy();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCofsCancel + 2]++; }
                return done;
            }
            public bool SnackOrig() { return false; }
        }

        // ---- standemptytype ----------------------------------------------------------------------------------------------

        public class CofsKindHook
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
                    float[] w = CofsWeights(ea, menu);
                    if (w == null || !CofsTry("standemptytype", kCofsStand)) return kind;
                    BaseFoodStand.FoodType again = (BaseFoodStand.FoodType)RandomUtil.GetWeightedIndex(w);
                    CofsDone(stand.GetAvailibleFoodGuids(again, s).Count > 0, kCofsStand);
                    return again;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCofsStand + 2]++; }
                return kind;
            }
            public BaseFoodStand.FoodType KindOrig(Sim s) { return BaseFoodStand.FoodType.None; }
        }

        // ---- coffeenorecipe ----------------------------------------------------------------------------------------------

        public class CofsCoffeeHook
        {
            public bool CoffeeHook()
            {
                try
                {
                    InteractionInstance it = (InteractionInstance)(object)this;
                    InteractionDefinition d = it.InteractionDefinition;
                    if (d != null && d.GetType() == sCofsPlain && it.InstanceActor != null && sCofsMachineDrink.GetValue(d) == null && CofsTry("coffeenorecipe", kCofsRecipe))
                    {
                        // What EA does when the row is named: this Sim's favourite.
                        sCofsMachineDrink.SetValue(d, HotBeverageMachine.GetFavoriteDrink(it.InstanceActor.SimDescription));
                        CofsDone(sCofsMachineDrink.GetValue(d) != null, kCofsRecipe);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kCofsRecipe + 2]++; }
                return CoffeeOrig();
            }
            public bool CoffeeOrig() { return false; }
        }
    }
}
