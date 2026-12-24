using System;
using System.Reflection;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Meals that are left standing (docs/12258). No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   platecancelspoil  [115430-115432] ON   a meal whose order is cancelled while it is plated gets its quality and spoils like any other
    //   putawaynohome     [115433-115435] ON   "Put away leftovers" is not offered where the fridge has no place for the food
    //   stovepotclear     [115436-115438] OFF  anybody may clean a burnt pot, pan or baking dish off a stove
    public static partial class Fixes
    {
        const int kMlsPlate = 115430, kMlsAway = 115433, kMlsPot = 115436;
        const BindingFlags kMlsAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // The three orders that ask for a cancel between "the plate is in the hand" and the call that finishes the meal.
        static readonly Type sMlsGrill = MlsType("CookingObjects.Grillable_Grill");
        static readonly Type sMlsMicro = MlsType("Appliances.Microwave_Cook");
        static readonly Type sMlsBowl = MlsType("CookingObjects.BowlLarge_Prepare");
        static readonly Type sMlsClean = MlsType("CookingObjects.CleanUp");
        static readonly FieldInfo sMlsGrillUsed = sMlsGrill != null ? sMlsGrill.GetField("mGrill", kMlsAll) : null;
        static ObjectGuid sMlsLast = ObjectGuid.InvalidObjectGuid;  // the dish finished last: never twice, also when it has no timer (food that cannot spoil)

        // EA's cooking orders are internal: found by name.
        static Type MlsType(string name) { return typeof(Grillable).Assembly.GetType("Sims3.Gameplay.Objects." + name, false); }

        static void ApplyMealsLeft()
        {
            if (ShortcutOn("platecancelspoil"))
            {
                if (sMlsGrill == null || sMlsMicro == null || sMlsBowl == null || sMlsGrillUsed == null) AppliedLog().Add("platecancelspoil: not found: Grillable_Grill.mGrill, Microwave_Cook or BowlLarge_Prepare");
                else Patch(typeof(InteractionInstance), "CheckForCancelAndCleanup", Type.EmptyTypes, typeof(MlsCancelHook), "CheckHook", "CheckOrig");
            }
            if (ShortcutOn("putawaynohome"))
                Patch(typeof(ServingContainer.PutAwayLeftovers), "CanContainerBePutAway", new Type[] { typeof(ServingContainer) }, typeof(MlsAwayHook), "CanHook", "CanOrig");
            if (ShortcutOn("stovepotclear"))
            {
                Type pot = MlsDefinition("Pot_CleanUp"), pan = MlsDefinition("FryingPan_CleanUp"), dish = MlsDefinition("BakingDish_CleanUp");
                if (sMlsClean == null || pot == null || pan == null || dish == null) AppliedLog().Add("stovepotclear: not found: CleanUp or one of its three definitions");
                // the order first: without it the entry would leave the stove's flame and smoke on
                else if (Patch(sMlsClean, "Run", Type.EmptyTypes, typeof(MlsCleanHook), "RunHook", "RunOrig"))
                {
                    Patch(pot, "Test", typeof(MlsPotHook), "TestHook", "TestOrig");
                    Patch(pan, "Test", typeof(MlsPanHook), "TestHook", "TestOrig");
                    Patch(dish, "Test", typeof(MlsDishHook), "TestHook", "TestOrig");
                }
            }
        }

        static Type MlsDefinition(string order)
        {
            Type t = MlsType("CookingObjects." + order);
            return t != null ? t.GetNestedType("Definition", kMlsAll) : null;
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is this dish done but not finished? A bowl that is still being mixed is not in use as a serving dish; a timer means EA was through.
        internal static bool MlsUnfinished(bool servingDish, bool foodLeft, bool spoiled, bool timer) { return servingDish && foodLeft && !spoiled && !timer; }

        // Has no fridge on this lot a place for the food? A dish that is not in the world is already on its way into a fridge.
        internal static bool MlsNoPlace(bool inWorld, bool household, bool sharedFridge) { return inWorld && !household && !sharedFridge; }

        // May it be cleaned off the stove?
        internal static bool MlsMayClear(bool burnt, bool inUse, bool charred) { return burnt && !inUse && !charred; }

        // ---- platecancelspoil ------------------------------------------------------------------------------------------------

        // EA has all of this in ServingContainer.PushFollowUpInteractionFinishedPreparation, which the cancel skips. Without its last
        // part: the dish is not put into the inventory, no next meal is started, and EA's clean-up puts the dish down as before.
        static void MlsFinish(InteractionInstance i)
        {
            Type t = i.GetType();
            if (t != sMlsGrill && t != sMlsMicro && t != sMlsBowl) return;
            Sim cook = i.InstanceActor;
            if (cook == null || !cook.HasExitReason(ExitReason.CancelExternal)) return;
            ServingContainer dish = cook.GetObjectInRightHand() as ServingContainer;
            if (dish == null || dish.CookingProcess == null || dish.CookingProcess.Recipe == null || dish.ObjectId == sMlsLast) return;
            ServingContainerGroup group = dish as ServingContainerGroup;
            if (!MlsUnfinished(group == null || group.BeingUsedAsServingContainer, dish.HasFoodLeft(), dish.IsSpoiled, dish.GetTimeToNextSpoilageState() != PreparedFood.kInvalidSpoilageTime)) return;
            if (!ShortcutOn("platecancelspoil")) { PatchCounters()[kMlsPlate]++; return; }
            sMlsLast = dish.ObjectId;
            ICookingAppliance with = t == sMlsGrill ? sMlsGrillUsed.GetValue(i) as ICookingAppliance : t == sMlsMicro ? i.Target as ICookingAppliance : null;
            dish.AddSpoilageAlarm();
            dish.CookingProcess.CompletedMakingARecipe(cook, with);
            if (group != null && cook.LotCurrent != null)
                foreach (Sim s in cook.LotCurrent.GetSims())
                    if (s != cook) ActiveTopic.AddToSim(s, "Thank For Cooking", cook.SimDescription);
            EventTracker.SendEvent(new CookedMealEvent(cook, dish, dish.CookingProcess.Quality, dish.CookingProcess.Recipe));
            bool there = !dish.CookingProcess.Recipe.CanSpoil || dish.GetTimeToNextSpoilageState() != PreparedFood.kInvalidSpoilageTime;
            PatchCounters()[there ? kMlsPlate + 1 : kMlsPlate + 2]++;
        }

        public class MlsCancelHook
        {
            public bool CheckHook()
            {
                try { MlsFinish((InteractionInstance)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMlsPlate + 2]++; }
                return CheckOrig();
            }
            public bool CheckOrig() { return false; }
        }

        // ---- putawaynohome ---------------------------------------------------------------------------------------------------

        public class MlsAwayHook
        {
            public static bool CanHook(ServingContainer container)
            {
                bool r = CanOrig(container);
                if (!r) return false;
                try
                {
                    Lot lot = container.LotCurrent;
                    if (lot == null || !MlsNoPlace(container.InWorld, lot.Household != null, lot.GetSharedFridgeInventory() != null)) return true;
                    bool on = ShortcutOn("putawaynohome");
                    PatchCounters()[on ? kMlsAway + 1 : kMlsAway]++;
                    return !on;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kMlsAway + 2]++; }
                return true;
            }
            public static bool CanOrig(ServingContainer container) { return false; }
        }

        // ---- stovepotclear ---------------------------------------------------------------------------------------------------

        // EA said no. Yes when the only reason was the stove and the food in it is burnt; the rest is EA's own test (CleanUp.Definition.Test).
        static bool MlsClear(Sim a, ICarryable target, bool isAutonomous)
        {
            try
            {
                Stove stove = target != null ? target.Parent as Stove : null;
                IPartOfCookingProcess food = target as IPartOfCookingProcess;
                if (stove == null || a == null || food == null || food.CookingProcess == null) return false;
                if (!MlsMayClear(food.CookingProcess.FoodState == FoodCookState.Burnt, stove.InUse || target.InUse, stove.Charred || target.Charred)) return false;
                if (isAutonomous && (a.HasTrait(TraitNames.Slob) || !target.IsServiceableBySim(a))) return false;
                if (ShortcutOn("stovepotclear")) return true;
                PatchCounters()[kMlsPot]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMlsPot + 2]++; }
            return false;
        }

        public class MlsPotHook
        {
            public bool TestHook(Sim a, ICarryable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) || MlsClear(a, target, isAutonomous); }
            public bool TestOrig(Sim a, ICarryable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class MlsPanHook
        {
            public bool TestHook(Sim a, ICarryable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) || MlsClear(a, target, isAutonomous); }
            public bool TestOrig(Sim a, ICarryable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class MlsDishHook
        {
            public bool TestHook(Sim a, ICarryable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) || MlsClear(a, target, isAutonomous); }
            public bool TestOrig(Sim a, ICarryable target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // EA's order takes a pot that is already in the hand. CarrySystem.PickUp takes nothing from a stove (a stove is no ISurface), so the Sim
        // goes to the place EA cooks from, takes the pot, and the stove is turned off as when a cook takes his pot: else its timer, flame and
        // smoke would go on with nothing on it.
        static bool MlsTake(Sim a, ICarryable pot, Stove stove)
        {
            Slot at = stove.GetContainedObject(Stove.kContainmentSlot_OvenShelf) == pot ? Slot.RoutingSlot_0 : Slot.RoutingSlot_1;
            if (!a.RouteToSlotAndCheckInUse(stove, at)) return false;
            if (pot.HasBeenDestroyed || pot.Parent != stove || pot.InUse || stove.Charred)
            {
                a.AddExitReason(ExitReason.ObjectInUse);
                return false;
            }
            if (!MlsOffStove(a, pot, stove)) return false;
            CarrySystem.EnterWhileHolding(a, pot);
            return true;
        }

        // Also called by the repro stovepotclear-force (agent, by name).
        public static bool MlsOffStove(Sim a, ICarryable pot, Stove stove)
        {
            pot.ParentToSlot(a, Sim.ContainmentSlots.RightHand);
            if (pot.Parent != a) { PatchCounters()[kMlsPot + 2]++; return false; }
            try
            {
                IPartOfCookingProcess food = pot as IPartOfCookingProcess;
                if (food != null) food.StopVFX();
                if (!stove.IsCookingSomething()) stove.StopCooking();
                PatchCounters()[kMlsPot + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kMlsPot + 2]++; }
            return true;
        }

        public class MlsCleanHook
        {
            public bool RunHook()
            {
                Interaction<Sim, ICarryable> i = (Interaction<Sim, ICarryable>)(object)this;
                ICarryable pot = i.Target;
                Stove stove = pot != null && !(pot is ServingContainer) ? pot.Parent as Stove : null;
                if (stove == null || !ShortcutOn("stovepotclear")) return RunOrig();
                if (!MlsTake(i.Actor, pot, stove)) return false;
                return RunOrig();
            }
            public bool RunOrig() { return false; }
        }
    }
}
