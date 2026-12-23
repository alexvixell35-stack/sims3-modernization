using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TuningValues;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.Store.Objects;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/12351: traits and rewards that EA forgot at some places. All ON by default, read per call; the hooks always go in.
    // [verified, IL] none of the hooked bodies asks for the trait. Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   suavesellershops [118021-118023] Suave Seller at the bookstore, comic, relic and nectar merchants, as at the grocery
    //   botsellertraits  [118024-118026] Suave Seller and Born Salesman for a Plumbot sold on the pedestal, as at the bot shop register
    //   storeoventraits  [118027-118029] a Natural Cook burns nothing in the Store oven or on the Store grill, as on the stove
    //   storeovenquality [118030-118032] EA's bonus points of Natural Cook, Born To Cook, Perfectionist count for that food
    public static partial class Fixes
    {
        const int kTplqSuave = 118021, kTplqBot = 118024, kTplqBurn = 118027, kTplqMeal = 118030;
        const BindingFlags kTplqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sTplqPrice = typeof(SellableUIItem).GetField("mActualPrice", kTplqAll);
        static readonly FieldInfo sTplqOvenBurn = typeof(WoodFireOven).GetField("mFoodWillBurn", kTplqAll);
        static readonly FieldInfo sTplqGrillBurn = typeof(TeppanyakiGrill).GetField("mFoodWillBurn", kTplqAll);
        static readonly FieldInfo sTplqOvenFood = typeof(WoodFireOven).GetField("mFoodContainer", kTplqAll);
        static readonly FieldInfo sTplqGrillFood = typeof(TeppanyakiGrill).GetField("mFoodContainer", kTplqAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool TplqCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void TplqError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyTraitPlaces()
        {
            Type[] sim = { typeof(Sim) }, smc = { typeof(StateMachineClient) };
            if (sTplqPrice == null) AppliedLog().Add("suavesellershops: SellableUIItem.mActualPrice not found, not patched");
            else
            {
                Patch(typeof(Bookstore), "CreateSellableUIItemList", sim, typeof(TplqBookHook), "Hook", "Orig");  // the book register asks it too
                Patch(typeof(HobbyShopRegister), "CreateSellableObjectsList", sim, typeof(TplqComicHook), "Hook", "Orig");
                Patch(typeof(RelicStoreRegister), "CreateSellableObjectsList", sim, typeof(TplqRelicHook), "Hook", "Orig");
                Patch(typeof(NectarRegister), "CreateSellableObjectsList", sim, typeof(TplqNectarHook), "Hook", "Orig");
            }
            Patch(typeof(ServoBotPedestal), "GetServoBotValue", sim, typeof(TplqBotHook), "Hook", "Orig");
            if (sTplqOvenBurn == null || sTplqOvenFood == null) AppliedLog().Add("storeoventraits: a field of WoodFireOven not found, oven not patched");
            else
            {
                Patch(typeof(WoodFireOven), "CheckBurn", smc, typeof(TplqOvenBurnHook), "Hook", "Orig");
                Patch(typeof(WoodFireOven), "GetRecipeFood", new Type[] { typeof(Sim), typeof(WoodFireOven.WOFoodInfo) }, typeof(TplqOvenMealHook), "Hook", "Orig");
            }
            if (sTplqGrillBurn == null || sTplqGrillFood == null) AppliedLog().Add("storeoventraits: a field of TeppanyakiGrill not found, grill not patched");
            else
            {
                Patch(typeof(TeppanyakiGrill), "CheckBurn", smc, typeof(TplqGrillBurnHook), "Hook", "Orig");
                Patch(typeof(TeppanyakiGrill), "GetRecipeFood", new Type[] { typeof(Sim), typeof(TeppanyakiGrill.TGFoodInfo) }, typeof(TplqGrillMealHook), "Hook", "Orig");
            }
        }

        // ---- suavesellershops: SellItem pays the price of the list, so raising the list raises both

        // Pure: EA's rounding (Grocery.ProcessObjects), at least one Simoleon more.
        internal static int TplqSuave(int price, float factor) { return price + Math.Max(1, (int)((float)price * (factor - 1f))); }

        static List<ISellableUIItem> TplqRaise(Sim seller, List<ISellableUIItem> list)
        {
            try
            {
                if (list == null || list.Count == 0 || seller == null || seller.TraitManager == null || !seller.TraitManager.HasElement(TraitNames.SuaveSeller)
                    || !TplqCase("suavesellershops", kTplqSuave)) return list;
                foreach (ISellableUIItem i in list)
                    if (i is SellableUIItem) sTplqPrice.SetValue(i, TplqSuave(i.ActualPrice, TraitTuning.SuaveSellerSellMultiplierStore));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TplqError("suavesellershops", kTplqSuave, e); }
            return list;
        }

        public class TplqBookHook
        {
            public static List<ISellableUIItem> Hook(Sim customer) { return TplqRaise(customer, Orig(customer)); }
            public static List<ISellableUIItem> Orig(Sim customer) { return null; }
        }
        public class TplqComicHook
        {
            public List<ISellableUIItem> Hook(Sim customer) { return TplqRaise(customer, Orig(customer)); }
            public List<ISellableUIItem> Orig(Sim customer) { return null; }
        }
        public class TplqRelicHook
        {
            public List<ISellableUIItem> Hook(Sim customer) { return TplqRaise(customer, Orig(customer)); }
            public List<ISellableUIItem> Orig(Sim customer) { return null; }
        }
        public class TplqNectarHook
        {
            public List<ISellableUIItem> Hook(Sim customer) { return TplqRaise(customer, Orig(customer)); }
            public List<ISellableUIItem> Orig(Sim customer) { return null; }
        }

        // ---- botsellertraits: asked once per sale (Sell.Run), before the question; the same number is shown and paid

        public class TplqBotHook  // `this` is the pedestal
        {
            protected int Hook(Sim bot) { return TplqBotValue((ServoBotPedestal)(object)this, bot, Orig(bot)); }
            protected int Orig(Sim bot) { return 0; }
        }

        static int TplqBotValue(ServoBotPedestal at, Sim bot, int value)
        {
            try
            {
                if (value <= 0 || bot == null) return value;
                Sim seller = null;  // Sell.Run needs a free pedestal and puts the seller, of the bot's household, on its use list first
                foreach (Sim s in at.ActorsUsingMe)
                    if (s != null && s.Household == bot.Household) { seller = s; break; }
                if (seller == null || seller.TraitManager == null) return value;
                float f = 1f;  // the register's two tests and factors (BotShopRegister.GetValueOfSale)
                if (seller.TraitManager.HasElement(TraitNames.SuaveSeller)) f *= TraitTuning.SuaveSellerSellMultiplierConsignment;
                if (seller.TraitManager.HasElement(TraitNames.BornSalesman)) f *= TraitTuning.BornSalesmanSellMultiplierConsignment;
                return f != 1f && TplqCase("botsellertraits", kTplqBot) ? (int)((float)value * f) : value;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TplqError("botsellertraits", kTplqBot, e); return value; }
        }

        // ---- storeoventraits: EA rolls and tells the animation; nothing is played before the caller's next line, so both can be taken back here

        public class TplqOvenBurnHook
        {
            protected void Hook(StateMachineClient smc) { Orig(smc); TplqNoBurn(this, sTplqOvenBurn, smc); }
            protected void Orig(StateMachineClient smc) { }
        }
        public class TplqGrillBurnHook
        {
            protected void Hook(StateMachineClient smc) { Orig(smc); TplqNoBurn(this, sTplqGrillBurn, smc); }
            protected void Orig(StateMachineClient smc) { }
        }

        static void TplqNoBurn(object place, FieldInfo willBurn, StateMachineClient smc)
        {
            try
            {
                Sim cook = smc == null ? null : smc.GetActor("x") as Sim;
                if (cook == null || cook.TraitManager == null || !(bool)willBurn.GetValue(place) || !cook.TraitManager.HasElement(TraitNames.NaturalCook)
                    || !TplqCase("storeoventraits", kTplqBurn)) return;
                willBurn.SetValue(place, false);
                smc.SetParameter("burn", YesOrNo.no);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TplqError("storeoventraits", kTplqBurn, e); }
        }

        // ---- storeovenquality: the finished dish gets the points the way EA's own "Kick Up a Notch" gives them to one

        public class TplqOvenMealHook
        {
            protected bool Hook(Sim actor, WoodFireOven.WOFoodInfo wofi)
            {
                bool made = Orig(actor, wofi);
                if (made) TplqBetter(actor, this, sTplqOvenFood);
                return made;
            }
            protected bool Orig(Sim actor, WoodFireOven.WOFoodInfo wofi) { return false; }
        }
        public class TplqGrillMealHook
        {
            protected bool Hook(Sim actor, TeppanyakiGrill.TGFoodInfo tgfi)
            {
                bool made = Orig(actor, tgfi);
                if (made) TplqBetter(actor, this, sTplqGrillFood);
                return made;
            }
            protected bool Orig(Sim actor, TeppanyakiGrill.TGFoodInfo tgfi) { return false; }
        }

        // The Store's own table gives a dish the lowest points of its quality step in EA's food table, so EA's UpdateQuality leads back to the same
        // quality without a bonus. It does not for food below Neutral (all 0 points): such a dish is left as it is.
        static void TplqBetter(Sim cook, object place, FieldInfo food)
        {
            try
            {
                ServingContainer dish = food.GetValue(place) as ServingContainer;
                CookingProcess cp = dish == null ? null : dish.CookingProcess;
                if (cp == null || cp.Recipe == null || cp.FoodState == FoodCookState.Burnt || cook == null || cook.TraitManager == null
                    || Cooking.GetQualityFromFoodPoints(cp.Recipe, cp.FoodPoints) != cp.Quality) return;
                TraitManager t = cook.TraitManager;
                bool natural = !cp.NaturalCookEnhanced && t.HasElement(TraitNames.NaturalCook) && cook.SkillManager.GetSkillLevel(SkillNames.Cooking) >= TraitTuning.NaturalCookTraitLevelToEnhanceFood
                    && RandomUtil.RandomChance01(TraitTuning.NaturalCookTraitChanceToPlayEnhanceAnimation);
                bool born = !cp.BornToCookEnhanced && t.HasElement(TraitNames.BornToCook);
                int more = (natural ? TraitTuning.NaturalCookTraitEnhanceFoodPoints : 0) + (born ? TraitTuning.BornToCookTraitEnhanceFoodPoints : 0)
                    + (t.HasElement(TraitNames.Perfectionist) ? TraitTuning.PerfectionistTraitEnhanceFoodPoints : 0);
                if (more <= 0 || !TplqCase("storeovenquality", kTplqMeal)) return;
                if (natural) cp.NaturalCookEnhanced = true;
                if (born) cp.BornToCookEnhanced = true;
                cp.FoodPoints += more;
                cp.UpdateQuality();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { TplqError("storeovenquality", kTplqMeal, e); }
        }
    }
}
