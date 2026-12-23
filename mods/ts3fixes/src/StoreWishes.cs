using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.SimIFace;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // docs/12346: Store oven and fryer meals and song request tips count for wishes; Anglers at the wishing well. All ON by default, read per
    // call; the hooks always go in. [verified, decompiled] Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   storecookwish [117861-117863] a meal from the wood fire oven or the deep fryer is a cooked meal, as at the Store grill
    //   djrequesttip  [117864-117866] the tip for a requested song counts for the DJ booth tip wish, as a watcher's tip does
    //   wellangler    [117867-117869] an Angler at the wishing well gets the pond's extra fun and shorter wait
    public static partial class Fixes
    {
        const int kStwqCook = 117861, kStwqTip = 117864, kStwqWell = 117867;
        const BindingFlags kStwqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sStwqOvenFood = typeof(WoodFireOven).GetField("mFoodContainer", kStwqAll);
        static readonly FieldInfo sStwqOvenBurnt = typeof(WoodFireOven).GetField("mFoodBurned", kStwqAll);
        static readonly Type sStwqWellFish = typeof(WishingWell).GetNestedType("FishHere", kStwqAll);
        static readonly FieldInfo sStwqWait = sStwqWellFish == null ? null : sStwqWellFish.GetField("mLoopLengthForNextFish", kStwqAll);
        static readonly FieldInfo sStwqPondFun = typeof(FishHere).GetField("kAnglerFunPerHour", kStwqAll);
        static readonly FieldInfo sStwqPondWait = typeof(FishingData).GetField("kPercentTimeReductionAnglerCatchFish", kStwqAll);

        // The case is there: count it. True: the switch is on, do it.
        static bool StwqCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void StwqError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyStoreWishes()
        {
            if (sStwqOvenFood == null || sStwqOvenBurnt == null) AppliedLog().Add("storecookwish: a field of WoodFireOven not found, oven not patched");
            else Patch(typeof(WoodFireOven), "GetRecipeFood", new Type[] { typeof(Sim), typeof(WoodFireOven.WOFoodInfo) }, typeof(StwqOvenHook), "Hook", "Orig");
            Patch(typeof(DeepFryerVegas), "FinishDeepFrying", new Type[] { typeof(Sim) }, typeof(StwqFryerHook), "Hook", "Orig");

            Patch(typeof(DJTurntable), "GetDJLevel", new Type[] { typeof(Sim) }, typeof(StwqLevelHook), "Hook", "Orig");
            Patch(typeof(DJTurntable.WaitForRequest), "GiveTipWithoutATipJar", new Type[] { typeof(Sim) }, typeof(StwqTipHook), "Hook", "Orig");

            if (sStwqWait == null || sStwqPondFun == null || sStwqPondWait == null) AppliedLog().Add("wellangler: a member of the fishing orders not found, not patched");
            else Patch(sStwqWellFish, "LoopFunc", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(StwqWellHook), "Hook", "Orig");
        }

        // ---- storecookwish

        public class StwqOvenHook  // `this` is the oven; asked once per meal, true = the meal is in the cook's hand
        {
            protected bool Hook(Sim actor, WoodFireOven.WOFoodInfo wofi)
            {
                bool made = Orig(actor, wofi);
                if (made) StwqOvenMeal((WoodFireOven)(object)this, actor);
                return made;
            }
            protected bool Orig(Sim actor, WoodFireOven.WOFoodInfo wofi) { return false; }
        }

        static void StwqOvenMeal(WoodFireOven oven, Sim cook)
        {
            try { StwqCooked(cook, sStwqOvenFood.GetValue(oven) as ServingContainer, (bool)sStwqOvenBurnt.GetValue(oven)); }
            catch (ResetException) { throw; }
            catch (Exception e) { StwqError("storecookwish", kStwqCook, e); }
        }

        // `this` is the fryer. Called once per batch, when it is fried and in the cook's hand; a broken-off batch never gets here. A dish that
        // still goes to the ice cream machine is counted here too, and only here: the machine changes the food in the same container.
        public class StwqFryerHook
        {
            protected void Hook(Sim actor)
            {
                Orig(actor);
                StwqFryerMeal((DeepFryerVegas)(object)this, actor);
            }
            protected void Orig(Sim actor) { }
        }

        static void StwqFryerMeal(DeepFryerVegas fryer, Sim cook)
        {
            try
            {
                ServingContainer dish = fryer.mFoodContainer as ServingContainer;
                StwqCooked(cook, dish, dish != null && dish.CookingProcess != null && dish.CookingProcess.FoodState == FoodCookState.Burnt);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { StwqError("storecookwish", kStwqCook, e); }
        }

        // What EA keeps nowhere for a finished dish: the ingredients. Neither fresh nor perfect nor a fish, so no wish about ingredients comes true.
        internal class StwqUnknownIngredient : CookedIngredient { }

        // The grill sends "cooked" for a burnt meal too, then "burnt". The event is the stove's own kind, with quality and recipe.
        // EA's wishes about ingredients (fresh, perfect, with fish) walk ChosenIngredients, which is null in every dish made this way; the throw would
        // make the EventTracker drop such a wish's listener for good. So the list is there while the event is out: it is handled before SendEvent returns.
        static void StwqCooked(Sim cook, ServingContainer dish, bool burnt)
        {
            if (cook == null || dish == null || dish.CookingProcess == null || dish.CookingProcess.Recipe == null || !StwqCase("storecookwish", kStwqCook)) return;
            CookingProcess cp = dish.CookingProcess;
            bool none = cp.ChosenIngredients == null;
            if (none) cp.ChosenIngredients = new List<CookedIngredient>(new CookedIngredient[] { new StwqUnknownIngredient() });
            try
            {
                EventTracker.SendEvent(new CookedMealEvent(cook, dish, cp.Quality, cp.Recipe));
                if (burnt) EventTracker.SendEvent(EventTypeId.kBurntMeal, cook, dish);
            }
            finally { if (none) cp.ChosenIngredients = null; }
        }

        // ---- djrequesttip

        // EA's tip method keeps the amount to itself. It asks the DJ's level, then pays, and nothing waits from there to its end: what the DJ's
        // household has more by then is the tip. Written at every question, valid only for the same task and only until that task waits again.
        static ObjectGuid sStwqTask = ObjectGuid.InvalidObjectGuid;
        static ObjectGuid sStwqTable = ObjectGuid.InvalidObjectGuid;
        static int sStwqFunds;

        public class StwqLevelHook  // `this` is the DJ booth
        {
            protected int Hook(Sim actor)
            {
                if (actor != null && actor.Household != null)
                {
                    sStwqTask = Simulator.CurrentTask;
                    sStwqTable = ((DJTurntable)(object)this).ObjectId;
                    sStwqFunds = actor.Household.FamilyFunds;
                }
                return Orig(actor);
            }
            protected int Orig(Sim actor) { return -1; }
        }

        public class StwqTipHook  // `this` is the order of the Sim who asked for the song
        {
            protected void Hook(Sim tipper)
            {
                if (sStwqTask == Simulator.CurrentTask) sStwqTask = ObjectGuid.InvalidObjectGuid;  // an older question of this task is no tip
                Orig(tipper);
                StwqTipped((InteractionInstance)(object)this, tipper);
            }
            protected void Orig(Sim tipper) { }
        }

        static void StwqTipped(InteractionInstance order, Sim tipper)
        {
            try
            {
                DJTurntable booth = order.Target as DJTurntable;
                if (booth == null || sStwqTask != Simulator.CurrentTask || sStwqTable != booth.ObjectId) return;  // he never got there
                sStwqTask = ObjectGuid.InvalidObjectGuid;
                Sim dj = booth.DJOwnerSim;
                if (dj == null || tipper == null || tipper.IsSelectable) return;  // EA pays the DJ only for a tipper nobody plays
                int tip = dj.Household.FamilyFunds - sStwqFunds;
                if (tip > 0 && StwqCase("djrequesttip", kStwqTip)) EventTracker.SendEvent(new EarnTipsWithDJBoothEvent(EventTypeId.kEarnXTipsWithYourDJBooth, dj, tip));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { StwqError("djrequesttip", kStwqTip, e); }
        }

        // ---- wellangler

        // Only the part a catch or the start added is shortened; the well's own waiting time stays the base.
        internal static float StwqShorter(float before, float after, float share) { return before + (after - before) * share; }

        public class StwqWellHook  // `this` is the well's fishing order
        {
            protected void Hook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                InteractionInstance order = (InteractionInstance)(object)this;
                bool angler = StwqWellStart(order);
                float before = angler ? (float)sStwqWait.GetValue(order) : 0f;
                Orig(smc, ld);
                if (angler) StwqWellNext(order, before);
            }
            protected void Orig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        // The first look of an Angler's order: the pond's extra fun, and a shorter first wait. The fun is the mark that this is done; it belongs to
        // the order, is saved with it and ends with it. The well's order adds none itself.
        static bool StwqWellStart(InteractionInstance order)
        {
            try
            {
                Sim s = order.InstanceActor as Sim;
                if (s == null || !s.TraitManager.HasElement(TraitNames.Angler)) return false;
                foreach (MotiveDelta d in order.MotiveDeltas) if (d.Motive == CommodityKind.Fun) return ShortcutOn("wellangler");
                if (!StwqWellCase(order)) return false;
                order.AddMotiveDelta(CommodityKind.Fun, (float)sStwqPondFun.GetValue(null));
                StwqWellNext(order, 0f);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { StwqError("wellangler", kStwqWell, e); return false; }
        }

        static WeakReference sStwqWould;  // the order counted last with the switch off, so that it counts once and not at every look

        static bool StwqWellCase(InteractionInstance order)
        {
            if (!ShortcutOn("wellangler"))
            {
                if (sStwqWould != null && object.ReferenceEquals(sStwqWould.Target, order)) return false;
                sStwqWould = new WeakReference(order);
            }
            return StwqCase("wellangler", kStwqWell);
        }

        static void StwqWellNext(InteractionInstance order, float before)
        {
            try
            {
                float after = (float)sStwqWait.GetValue(order);
                if (after > before) sStwqWait.SetValue(order, StwqShorter(before, after, (float)sStwqPondWait.GetValue(null)));
            }
            catch (ResetException) { throw; }
            catch (Exception e) { StwqError("wellangler", kStwqWell, e); }
        }
    }
}
