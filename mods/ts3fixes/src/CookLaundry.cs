using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Miscellaneous;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.TuningValues;
using Quality = Sims3.Gameplay.Objects.Quality;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/12340: cooking and laundry. All ON by default, read per call; the hooks always go in. [verified, decompiled]
    // Counters are would (switch off) / fixed (switch on) / errors.
    //
    //   wetpileowner    [117631-117633] wet clothes taken out of a public washer belong to the Sim who carries them, so that he can go on after a drop
    //   borntocookboard [117634-117636] Born To Cook counts for dishes that are finished on the cutting board
    //   stovetakeoff    [117637-117639] food a better cook left done or burnt on the stove or in the oven can be taken off by others
    public static partial class Fixes
    {
        const int kCklqPile = 117631, kCklqBoard = 117634, kCklqStove = 117637;
        const BindingFlags kCklqAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static readonly FieldInfo sCklqPileField = typeof(WashingMachine.DryClothesBase).GetField("mClothingPile", kCklqAll);
        static readonly FieldInfo sCklqStarField = typeof(CookingProcess).GetField("kStarChefBuffStrengthMultiplier", kCklqAll);

        static readonly Type sCklqBoardType = typeof(Pot).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects.CuttingBoard_Prepare");
        static readonly Type sCklqPotDef = typeof(Pot).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects.Pot_CookOnStove+Definition");
        static readonly Type sCklqPanDef = typeof(Pot).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects.FryingPan_CookOnStove+Definition");
        static readonly Type sCklqDishDef = typeof(Pot).Assembly.GetType("Sims3.Gameplay.Objects.CookingObjects.BakingDish_CookInOven+Definition");

        // The case is there: count it. True: the switch is on, do it.
        static bool CklqCase(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static void CklqError(string sw, int slot, Exception e)
        {
            if (PatchCounters()[slot + 2]++ < 5) DiagLine(sw + ": error " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace);
        }

        static void ApplyCookLaundry()
        {
            Type tip = typeof(GreyedOutTooltipCallback).MakeByRefType();
            if (sCklqPileField == null) AppliedLog().Add("wetpileowner: DryClothesBase.mClothingPile not found, not patched");
            else Patch(typeof(WashingMachine), "RemoveClothes", Type.EmptyTypes, typeof(CklqRemoveHook), "Hook", "Orig");
            if (sCklqBoardType == null) AppliedLog().Add("borntocookboard: CuttingBoard_Prepare not found, not patched");
            else Patch(sCklqBoardType, "Process_Done", Type.EmptyTypes, typeof(CklqBoardHook), "Hook", "Orig");
            if (sCklqPotDef == null || sCklqPanDef == null || sCklqDishDef == null) { AppliedLog().Add("stovetakeoff: an order at the stove was not found, not patched"); return; }
            Patch(typeof(CookingProcess), "MoveToNextStep", new Type[] { typeof(IPartOfCookingProcess), typeof(Sim) }, typeof(CklqStepHook), "Hook", "Orig");
            Patch(typeof(Food), "CheckForRandomFailure", new Type[] { typeof(Sim), typeof(IPartOfCookingProcess) }, typeof(CklqFailHook), "Hook", "Orig");
            Patch(typeof(CookingProcess), "CompletedMakingARecipe", new Type[] { typeof(Sim), typeof(ICookingAppliance) }, typeof(CklqScoreHook), "Hook", "Orig");
            Patch(typeof(ServingContainer), "PushFollowUpInteractionFinishedPreparation", new Type[] { typeof(Sim), typeof(bool), typeof(ICookingAppliance) }, typeof(CklqFollowHook), "Hook", "Orig");
            Patch(sCklqPotDef, "Test", new Type[] { typeof(Sim), typeof(Pot), typeof(bool), tip }, typeof(CklqPotHook), "Hook", "Orig");
            Patch(sCklqPanDef, "SpecificTest", new Type[] { typeof(Sim), typeof(FryingPan), typeof(bool), tip }, typeof(CklqPanHook), "Hook", "Orig");
            Patch(sCklqDishDef, "SpecificTest", new Type[] { typeof(Sim), typeof(BakingDish), typeof(bool), tip }, typeof(CklqDishHook), "Hook", "Orig");
        }

        // ---- wetpileowner

        public class CklqRemoveHook  // `this` is the washer
        {
            // EA's "toss clothes on the floor" sets the owner on the pile, "dry clothes" forgets it. Here the pile exists already and its Sim
            // is in the washer's list of users. The pile becomes his, as the dryer does when he fills it: EA lets a player's Sim take out the
            // wash of his family, and the pile lets nobody but its owner go on.
            protected void Hook()
            {
                WashingMachine w = (WashingMachine)(object)this;
                try
                {
                    if (w.LaundryOwnerId != 0 && w.LotCurrent != null && w.LotCurrent.IsCommunityLot)
                        foreach (Sim s in w.ActorsUsingMe)
                        {
                            WashingMachine.DryClothesBase dry = s == null ? null : s.CurrentInteraction as WashingMachine.DryClothesBase;
                            ClothingPileWet pile = dry == null || !object.ReferenceEquals(dry.Target, w) ? null : sCklqPileField.GetValue(dry) as ClothingPileWet;
                            if (pile != null && pile.LaundryOwnerId == 0 && CklqCase("wetpileowner", kCklqPile)) pile.LaundryOwnerId = s.SimDescription.SimDescriptionId;
                        }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { CklqError("wetpileowner", kCklqPile, e); }
                Orig();
            }
            protected void Orig() { }
        }

        // ---- borntocookboard

        public class CklqBoardHook  // `this` is the order at the cutting board, and the dish is done there
        {
            protected bool Hook()
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    Sim s = i.InstanceActor as Sim;
                    IPartOfCookingProcess board = i.Target as IPartOfCookingProcess;
                    if (s != null && board != null && board.CookingProcess != null && !board.CookingProcess.BornToCookEnhanced && s.HasTrait(TraitNames.BornToCook)
                        && CklqCase("borntocookboard", kCklqBoard)) board.CookingProcess.BornToCookEnhanced = true;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { CklqError("borntocookboard", kCklqBoard, e); }
                return Orig();
            }
            protected bool Orig() { return false; }
        }

        // ---- stovetakeoff

        // EA's own skill test (CookingProcess.InteractionTest).
        static bool CklqTooHard(Sim s, Recipe r)
        {
            if (r == null || r.IsSnack) return false;
            Cooking skill = s.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
            return (skill == null ? 0 : skill.SkillLevel) < r.CookingSkillLevelRequired;
        }

        // Done food of another cook, and too hard for this Sim. EA notes the cook only when the dish is made, CklqStepHook earlier; food that
        // was on the stove before has no cook (0) and gets none.
        static bool CklqOthersFood(Sim s, CookingProcess p)
        {
            return s != null && p != null && p.IsDoneCooking && p.PreparerId != s.SimDescription.SimDescriptionId && CklqTooHard(s, p.Recipe);
        }

        static Sim CklqCook(CookingProcess p)
        {
            SimDescription d = SimDescription.Find(p.PreparerId);
            Sim s = d == null ? null : d.CreatedSim;
            return s == null || s.HasBeenDestroyed ? null : s;
        }

        // Everything EA asks for but the skill, never of a Sim's own accord, and not while the cook has an order on this very food.
        static bool CklqMayTake(Sim s, IPartOfCookingProcess food, bool autonomous)
        {
            if (autonomous || food == null || !s.IsHuman || !s.SimDescription.TeenOrAbove || !CklqOthersFood(s, food.CookingProcess)) return false;
            Stove stove = food.Parent as Stove;
            if (stove == null || stove.InUse || stove.Charred || food.InUse || food.LotCurrent == null || food.Charred) return false;
            Sim cook = CklqCook(food.CookingProcess);
            if (cook != null && cook.InteractionQueue != null)
                foreach (InteractionInstance i in cook.InteractionQueue.InteractionList)
                    if (i != null && object.ReferenceEquals(i.Target, food)) return false;
            return true;
        }

        static bool CklqTest(bool eas, Sim s, IPartOfCookingProcess food, bool autonomous)
        {
            if (eas) return true;
            try { return s != null && CklqMayTake(s, food, autonomous) && CklqCase("stovetakeoff", kCklqStove); }
            catch (ResetException) { throw; }
            catch (Exception e) { CklqError("stovetakeoff", kCklqStove, e); return false; }
        }

        public class CklqPotHook
        {
            protected bool Hook(Sim a, Pot target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return CklqTest(Orig(a, target, isAutonomous, ref tip), a, target, isAutonomous); }
            protected bool Orig(Sim a, Pot target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class CklqPanHook
        {
            protected bool Hook(Sim a, FryingPan target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return CklqTest(Orig(a, target, isAutonomous, ref tip), a, target, isAutonomous); }
            protected bool Orig(Sim a, FryingPan target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class CklqDishHook
        {
            protected bool Hook(Sim a, BakingDish target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return CklqTest(Orig(a, target, isAutonomous, ref tip), a, target, isAutonomous); }
            protected bool Orig(Sim a, BakingDish target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        // Is this Sim taking off what another one cooked? EA lets nobody else without the skill get this far.
        static bool CklqTakeOff(Sim s, CookingProcess p) { return ShortcutOn("stovetakeoff") && CklqOthersFood(s, p); }

        public class CklqStepHook
        {
            // EA's constructor drops the Sim who cooks. Note him in EA's own field when the food goes into the pot, pan or dish; EA writes
            // the field again when the dish is made.
            public static void Hook(IPartOfCookingProcess cookingObject, Sim cook)
            {
                try
                {
                    if (cook != null && (cookingObject is Pot || cookingObject is FryingPan || cookingObject is BakingDish) && cookingObject.CookingProcess != null && ShortcutOn("stovetakeoff"))
                        cookingObject.CookingProcess.SetFinalPreparer(cook.SimDescription);
                }
                catch (ResetException) { throw; }
                catch (Exception e) { CklqError("stovetakeoff", kCklqStove, e); }
                Orig(cookingObject, cook);
            }
            public static void Orig(IPartOfCookingProcess cookingObject, Sim cook) { }
        }

        public class CklqFailHook
        {
            // EA rolls for burning when the food comes off, by the skill of the Sim who takes it off: here by the cook's. No roll without him.
            public static Food.FailureState Hook(Sim sim, IPartOfCookingProcess target)
            {
                Sim roller = sim;
                try
                {
                    if (target != null && target.Parent is Stove && CklqTakeOff(sim, target.CookingProcess) && target.CookingProcess.FoodState != FoodCookState.Burnt)
                    {
                        roller = CklqCook(target.CookingProcess);
                        if (roller == null) return Food.FailureState.None;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { CklqError("stovetakeoff", kCklqStove, e); roller = sim; }
                return Orig(roller, target);
            }
            public static Food.FailureState Orig(Sim sim, IPartOfCookingProcess target) { return Food.FailureState.None; }
        }

        public class CklqScoreHook  // `this` is the CookingProcess of the finished dish
        {
            protected void Hook(Sim cook, ICookingAppliance applianceUsed)
            {
                Sim credited = cook;
                try
                {
                    CookingProcess p = (CookingProcess)(object)this;
                    if (applianceUsed is Stove && CklqTakeOff(cook, p))
                    {
                        SimDescription d = SimDescription.Find(p.PreparerId);
                        // EA's order has just set these two by the traits of the Sim at the stove
                        p.BornToCookEnhanced = d != null && d.TraitManager.HasElement(TraitNames.BornToCook);
                        p.NaturalCookEnhanced = p.NaturalCookEnhanced && d != null && d.TraitManager.HasElement(TraitNames.NaturalCook);
                        credited = CklqCook(p);
                        if (credited == null)
                        {
                            CklqScoreAbsent(d, p, applianceUsed);
                            CklqClearListeners(p);
                            return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception e) { CklqError("stovetakeoff", kCklqStove, e); credited = cook; }
                Orig(credited, applianceUsed);
            }
            protected void Orig(Sim cook, ICookingAppliance applianceUsed) { }
        }

        delegate void CklqVoid();
        static void CklqClearListeners(CookingProcess p) { ((CklqVoid)Bind(typeof(CklqVoid), p, typeof(CookingProcess).GetMethod("ClearObjectListeners", kCklqAll)))(); }

        // The cook is unknown or not in the world (moved away, died, at home during a trip): EA's sum with his skill and traits. What needs the Sim is
        // left out: the bonus moodlet of better equipment, his skill gain and his recipe count.
        static void CklqScoreAbsent(SimDescription d, CookingProcess p, ICookingAppliance stove)
        {
            Cooking skill = d == null || d.SkillManager == null ? null : d.SkillManager.GetSkill<Cooking>(SkillNames.Cooking);
            bool burnt = p.FoodState == FoodCookState.Burnt;
            if (burnt) p.FoodPoints = Food.NumFoodPointsBurnt;
            else
            {
                int n = Cooking.RecipeLevelFoodPoints[p.Recipe.CookingSkillLevelRequired] + stove.ApplianceBonusFoodPoints;
                if (skill != null) n += (int)skill.GetFoodPointsFromRecipePractice(p.Recipe);
                if (p.NaturalCookEnhanced) n += TraitTuning.NaturalCookTraitEnhanceFoodPoints;
                if (p.BornToCookEnhanced) n += TraitTuning.BornToCookTraitEnhanceFoodPoints;
                if (d != null && d.TraitManager.HasElement(TraitNames.Perfectionist)) n += TraitTuning.PerfectionistTraitEnhanceFoodPoints;
                if (p.ChosenIngredients != null) foreach (CookedIngredient c in p.ChosenIngredients) n += c.GetFoodPoints();
                n = (int)(n * stove.ApplianceFoodPointMultiplier);
                if (p.Quantity == Recipe.MealQuantity.Group) n = (int)(n * Food.QualityMultiplierForServedFood);
                p.FoodPoints = n;
            }
            p.UpdateQuality();
            if (burnt || skill == null) return;
            if (skill.IsStarChef() && sCklqStarField != null) p.BuffStrength = (int)((float)sCklqStarField.GetValue(null) * p.BuffStrength);
            if (p.Quality != Quality.Perfect && skill.IsMenuMaven()) p.Quality++;
            if (p.Quality != Quality.Perfect && d.TraitManager.HasElement(TraitNames.EfficientChip)) p.Quality++;
        }

        public class CklqFollowHook  // `this` is the finished dish
        {
            // EA's steps with the cook in the place of the Sim who took the food off. Left out: the food does not go into the other Sim's
            // pocket, and "make many" does not send him to cook a recipe he can't.
            protected void Hook(Sim simToPushOnto, bool justFinishedMealPreparation, ICookingAppliance applianceUsed)
            {
                ServingContainer dish = (ServingContainer)(object)this;
                bool takeOff = false;
                try { takeOff = justFinishedMealPreparation && applianceUsed is Stove && CklqTakeOff(simToPushOnto, dish.CookingProcess); }
                catch (ResetException) { throw; }
                catch (Exception e) { CklqError("stovetakeoff", kCklqStove, e); }
                if (!takeOff) { Orig(simToPushOnto, justFinishedMealPreparation, applianceUsed); return; }
                CookingProcess p = dish.CookingProcess;
                SimDescription cook = SimDescription.Find(p.PreparerId);
                if (dish is ServingContainerGroup && cook != null)
                    foreach (Sim s in simToPushOnto.LotCurrent.GetSims())
                        if (s.SimDescription != cook) ActiveTopic.AddToSim(s, "Thank For Cooking", cook);
                p.CompletedMakingARecipe(simToPushOnto, applianceUsed);  // CklqScoreHook gives it to the cook
                dish.AddSpoilageAlarm();
                Sim there = CklqCook(p);
                if (there != null) EventTracker.SendEvent(new CookedMealEvent(there, dish, p.Quality, p.Recipe));
                dish.PushFollowUpEatOrPutDownAfterFinishedPreparation(simToPushOnto);
            }
            protected void Orig(Sim simToPushOnto, bool justFinishedMealPreparation, ICookingAppliance applianceUsed) { }
        }

        // docs/12340 harness check. "run" and "result" change nothing.
        public static object CookLaundryCheck(string what)
        {
            if (what == "result") return CklqLine("wetpileowner", kCklqPile) + "\n" + CklqLine("borntocookboard", kCklqBoard) + "\n" + CklqLine("stovetakeoff", kCklqStove);
            if (what != "run") return "cooklaundry <run|result>";
            string gone = "";
            foreach (Type hook in new Type[] { typeof(CklqRemoveHook), typeof(CklqBoardHook), typeof(CklqPotHook), typeof(CklqPanHook), typeof(CklqDishHook), typeof(CklqStepHook), typeof(CklqFailHook), typeof(CklqScoreHook), typeof(CklqFollowHook) })
                if (EpSwapCount(hook) <= 0) gone += " " + hook.Name;
            return "cooklaundry check: hooks missing:" + (gone.Length == 0 ? " none" : gone) + "; verdict: " + (gone.Length == 0 ? "OK" : "UNEXPECTED");
        }

        static string CklqLine(string sw, int slot)
        {
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
