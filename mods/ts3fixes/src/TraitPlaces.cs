using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Miscellaneous.Shopping;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.TimeTravel;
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
        static readonly FieldInfo sTplqRelicData = typeof(RelicStoreRegister).GetField("sRelicRegisterData", kTplqAll);
        static readonly FieldInfo sTplqOvenBurn = typeof(WoodFireOven).GetField("mFoodWillBurn", kTplqAll);
        static readonly FieldInfo sTplqGrillBurn = typeof(TeppanyakiGrill).GetField("mFoodWillBurn", kTplqAll);
        static readonly FieldInfo sTplqOvenFood = typeof(WoodFireOven).GetField("mFoodContainer", kTplqAll);
        static readonly FieldInfo sTplqGrillFood = typeof(TeppanyakiGrill).GetField("mFoodContainer", kTplqAll);

        static readonly FieldInfo sTplqMarkup = typeof(ServoBotPedestal).GetField("kBotShopMarkup", kTplqAll);
        static readonly FieldInfo sTplqBuilder = typeof(ServoBotPedestal).GetField("kBonusSimoleons", kTplqAll);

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
            if (sTplqPrice == null || sTplqRelicData == null) AppliedLog().Add("suavesellershops: SellableUIItem.mActualPrice or RelicStoreRegister.sRelicRegisterData not found, not patched");
            else
            {
                Patch(typeof(Bookstore), "CreateSellableUIItemList", sim, typeof(TplqBookHook), "Hook", "Orig");  // the book register asks it too
                Patch(typeof(HobbyShopRegister), "CreateSellableObjectsList", sim, typeof(TplqComicHook), "Hook", "Orig");
                Patch(typeof(RelicStoreRegister), "CreateSellableObjectsList", sim, typeof(TplqRelicHook), "Hook", "Orig");
                Patch(typeof(NectarRegister), "CreateSellableObjectsList", sim, typeof(TplqNectarHook), "Hook", "Orig");
            }
            if (sTplqMarkup == null || sTplqBuilder == null) AppliedLog().Add("botsellertraits: a price field of ServoBotPedestal not found, not patched");
            else Patch(typeof(ServoBotPedestal), "GetServoBotValue", sim, typeof(TplqBotHook), "Hook", "Orig");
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

        // Pure: `paid` is what EA pays, `most` what the same merchant asks for the thing (0: he does not sell it). Never below EA's price.
        internal static int TplqSuave(int paid, float factor, int most)
        {
            int more = TplqSuave(paid, factor);
            return most > 0 ? Math.Min(more, Math.Max(paid, most)) : more;
        }

        // Our limit (docs/12351): the bonus must not make buying and selling back at the same merchant pay where it did not before.
        // A bought book, comic or bottle carries the price paid (InitialStoreDepreciation) and EA pays less for it: no more than that price.
        // Relics, gems and metals carry no such price: the merchant's own ask for that kind.
        static int TplqMost(Sim seller, GameObject thing, int paid, RelicStoreRegister at)
        {
            if (at == null) return paid < thing.PurchasedPrice ? thing.PurchasedPrice : 0;
            int list = TplqRelicList(thing);
            if (list <= 0) return 0;
            float f = 1f;  // ShoppingRegister.GetSalePercentage and ShowShoppingDialog
            if (seller.TraitManager.HasElement(TraitNames.Haggler)) f *= 1f - TraitTuning.HagglerSalePercentAdd / 100f;
            return new StoreItem(null, list, null, default(ThumbnailKey), null, null, null, null).GetPrice(at.PercentModifier, (int)((1f - f) * 100f), 0, 0);
        }

        // The merchant's list value (before his 15 percent) for this kind of thing; 0: he sells no such thing (cut gems, bars, analysed relics).
        static int TplqRelicList(GameObject thing)
        {
            Relic relic = thing as Relic;
            CollectableRelic kind = thing as CollectableRelic;
            if (relic != null && relic.HasBeenAnalyzed) return 0;
            if (relic != null && kind == null) return relic.Cost;  // a plain relic is made with the value it is sold at
            RockGemMetalBase rock = thing as RockGemMetalBase;
            Gem gem = thing as Gem;
            Metal metal = thing as Metal;
            if (relic == null && (rock == null || (gem != null && gem.IsCut()) || (metal != null && metal.HasBeenSmelt))) return 0;
            List<RelicRegisterData> all = sTplqRelicData.GetValue(null) as List<RelicRegisterData>;
            int least = 0;
            if (all != null)
                foreach (RelicRegisterData d in all)
                    if (d != null && d.Value > 0 && (kind != null ? d.RelicType == RelicRegisterDataTypes.CollectibleRelic && d.CollectableRelicType == kind.CollectionType
                            : d.RelicType == RelicRegisterDataTypes.GemMetal && d.GemMetalType == rock.Guid) && (least == 0 || d.Value < least)) least = d.Value;
            return least;
        }

        static List<ISellableUIItem> TplqRaise(Sim seller, List<ISellableUIItem> list) { return TplqRaise(seller, list, null); }

        static List<ISellableUIItem> TplqRaise(Sim seller, List<ISellableUIItem> list, RelicStoreRegister at)
        {
            try
            {
                if (list == null || list.Count == 0 || seller == null || seller.TraitManager == null || !seller.TraitManager.HasElement(TraitNames.SuaveSeller)
                    || !TplqCase("suavesellershops", kTplqSuave)) return list;
                foreach (ISellableUIItem i in list)
                {
                    GameObject thing = i is SellableUIItem ? GameObject.GetObject<GameObject>(i.ItemRef) : null;
                    if (thing != null) sTplqPrice.SetValue(i, TplqSuave(i.ActualPrice, TraitTuning.SuaveSellerSellMultiplierStore, TplqMost(seller, thing, i.ActualPrice, at)));
                }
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
        public class TplqRelicHook  // `this` is the register
        {
            public List<ISellableUIItem> Hook(Sim customer) { return TplqRaise(customer, Orig(customer), (RelicStoreRegister)(object)this); }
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

        // Pure: what Sell.Run pays for this value after its own two extras.
        internal static int TplqBotPaid(int value, float honored, float builder)
        {
            if (honored != 1f) value = (int)((float)value * honored);
            return builder != 0f ? value + (int)((float)value * builder) : value;
        }

        // Pure. Our limit (docs/12351): with the traits nobody gets more for a bot than the pedestal asks a buyer for it (`ask`), or buying
        // and selling it back would pay. EA's extras come after this method, so they are counted here. Never below EA's own value.
        internal static int TplqBotLimit(int value, float factor, int ask, float honored, float builder)
        {
            int more = (int)((float)value * factor);
            if (TplqBotPaid(more, honored, builder) <= ask) return more;
            more = Math.Min(more, (int)((float)ask / (honored * (1f + builder))) + 1);
            while (more > value && TplqBotPaid(more, honored, builder) > ask) more--;
            return Math.Max(value, more);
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
                if (f == 1f || !TplqCase("botsellertraits", kTplqBot)) return value;
                float honored = seller.BuffManager != null && seller.BuffManager.HasElement(BuffNames.HonoredRoboticist) ? ParentOfRoboticsRecordData.kSellPriceMultiplier : 1f;
                SkillBasedCareer job = seller.SimDescription.OccupationAsSkillBasedCareer;
                float builder = job != null && job.Guid == OccupationNames.BotBuilder ? (float)sTplqBuilder.GetValue(null) : 0f;
                return TplqBotLimit(value, f, Convert.ToInt32((float)value * (float)sTplqMarkup.GetValue(null)), honored, builder);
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
        // quality without a bonus. Food below Neutral has 0 points there as Neutral has, and EA's table reads 0 as Neutral: the comparison below leaves such a dish as it is.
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
