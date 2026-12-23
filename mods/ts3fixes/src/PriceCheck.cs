using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.PerformanceObjects;
using Sims3.Gameplay.Objects.Toys;
using Sims3.Gameplay.Roles;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/12332: a price that is not the one that is taken, or is never checked. Read per call. [verified, decompiled]
    //
    // venuerentprice (ON): the map that picks a venue for a party. Picking another venue writes and checks the plain fee although "exclusive" is
    //   still ticked, and the renting takes the fee times EA's factor. Now EA's own handler of the tick box runs again for the new venue. A free lot
    //   gets the confirm button back that a venue too dear had switched off. The fee stays EA's.
    // roundfunds (OFF, takes something away): "Buy A Round" never asks for the money, its two sibling orders do. Asks for the price of the Sims who
    //   can be served, with the siblings' text.
    // toyovenfunds (ON): "Bake Plate Of..." at the toy oven shows a price and never asks for the money. Asks for it, with EA's text for recipes.
    // bribeexact (ON): the private eye's bribe is missing when the family has exactly its amount.
    // boardingfunds (ON): the child at boarding school asks for money by phone. "Yes" without the money counts as a refusal without a word. Now EA's
    //   text says that the money is missing. What follows (the relationship) stays EA's.
    // Counters: venuerentprice [117304] would (off), [117305] fixed (on), [117306] errors, [117307] free lot with a dead button (off), [117308] button
    //   back (on); roundfunds [117309] would, [117310] refused, [117311] errors, [117312] enough for the Sims served, though not for all on the lot;
    //   toyovenfunds [117313] would, [117314] refused, [117315] errors; bribeexact [117316] would, [117317] offered, [117318] errors; boardingfunds
    //   [117319] a family that may not have the money was asked (off), [117320] "Yes" without the money, text shown (on), [117321] errors.
    public static partial class Fixes
    {
        const int kPrcVenWould = 117304, kPrcVenFixed = 117305, kPrcVenErr = 117306, kPrcFreeWould = 117307, kPrcFreeFixed = 117308;
        const int kPrcRndWould = 117309, kPrcRndFixed = 117310, kPrcRndErr = 117311, kPrcRndEnough = 117312;
        const int kPrcToyWould = 117313, kPrcToyFixed = 117314, kPrcToyErr = 117315;
        const int kPrcBriWould = 117316, kPrcBriFixed = 117317, kPrcBriErr = 117318;
        const int kPrcBrdWould = 117319, kPrcBrdFixed = 117320, kPrcBrdErr = 117321;
        const BindingFlags kPrcAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        delegate void PrcClick(WindowBase sender, UIButtonClickEventArgs args);
        static MethodInfo sPrcTick;
        static FieldInfo sPrcResult, sPrcCosts, sPrcExclusive, sPrcConfirm;
        static FieldInfo sPrcRecipe, sPrcMeal, sPrcPath, sPrcOven;
        static FieldInfo sPrcBribe;
        static FieldInfo sPrcYes, sPrcNo;

        // Nothing may leave this step: an exception here would keep every later fix out
        static void ApplyPriceCheck()
        {
            try { ApplyPriceCheckHooks(); }
            catch (Exception e) { AppliedLog().Add("pricecheck: " + e.Message); }
        }

        static void ApplyPriceCheckHooks()
        {
            Type[] test = new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };

            Type map = typeof(MapTagPickerDialog);
            sPrcTick = map.GetMethod("OnExclusiveAccessClick", kPrcAll);
            sPrcResult = map.GetField("mResult", kPrcAll);
            sPrcCosts = map.GetField("mbForceShowCost", kPrcAll);
            sPrcExclusive = map.GetField("mExclusiveAccessButton", kPrcAll);
            sPrcConfirm = map.GetField("mConfirmButton", kPrcAll);
            if (sPrcTick == null || sPrcResult == null || sPrcCosts == null || sPrcExclusive == null || sPrcConfirm == null) AppliedLog().Add("venuerentprice: an EA member was not found, not patched");
            else Patch(map, "OnMapTagSelect", new Type[] { typeof(IMapTagPickerInfo) }, typeof(PrcVenueHook), "Hook", "Orig");

            Type round = typeof(ShowStage).GetNestedType("BuyARoundInteraction", kPrcAll), roundDef = round == null ? null : round.GetNestedType("Definition", kPrcAll);
            if (roundDef == null) AppliedLog().Add("roundfunds: an EA member was not found, not patched");
            else Patch(roundDef, "Test", test, typeof(PrcRoundHook), "Hook", "Orig");

            Type bake = typeof(ToyOven.Bake).GetNestedType("Definition", kPrcAll);
            sPrcOven = typeof(ToyOven).GetField("kOvenContainmentSlot", kPrcAll);
            if (bake != null)
            {
                sPrcRecipe = bake.GetField("ChosenRecipe", kPrcAll);
                sPrcMeal = bake.GetField("MealQuantity", kPrcAll);
                sPrcPath = bake.GetField("MenuPath", kPrcAll);
            }
            if (sPrcOven == null || sPrcRecipe == null || sPrcMeal == null || sPrcPath == null) AppliedLog().Add("toyovenfunds: an EA member was not found, not patched");
            else Patch(bake, "Test", new Type[] { typeof(Sim), typeof(ToyOven), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PrcToyHook), "Hook", "Orig");

            Type bribe = typeof(Proprietor).Assembly.GetType("Sims3.Gameplay.Opportunities.BribeSimForInformation+Definition", false);
            sPrcBribe = bribe == null ? null : bribe.GetField("mBribeAmount", kPrcAll);
            if (sPrcBribe == null) AppliedLog().Add("bribeexact: an EA member was not found, not patched");
            else Patch(bribe, "Test", test, typeof(PrcBribeHook), "Hook", "Orig");

            sPrcYes = typeof(BoardingSchool).GetField("kLTRChangeNeedMoneyAccepted", kPrcAll);
            sPrcNo = typeof(BoardingSchool).GetField("kLTRChangeNeedMoneyDenied", kPrcAll);
            if (sPrcYes == null || sPrcNo == null) AppliedLog().Add("boardingfunds: an EA member was not found, not patched");
            else Patch(typeof(BoardingSchool.PhoneCallBoardingSchoolNeedMoney), "OnAnswered", Type.EmptyTypes, typeof(PrcBoardHook), "Hook", "Orig");
        }

        // ---- venuerentprice
        public class PrcVenueHook
        {
            public void Hook(IMapTagPickerInfo tagInfo)
            {
                Orig(tagInfo);
                try { PrcVenuePicked(this, tagInfo); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrcVenErr]++; }
            }
            public void Orig(IMapTagPickerInfo tagInfo) { }
        }

        static void PrcVenuePicked(object dialog, IMapTagPickerInfo picked)
        {
            // a lot EA refuses leaves the old choice; the other users of this map show no fee and have no tick box
            if (picked == null || sPrcResult.GetValue(dialog) != picked || !(bool)sPrcCosts.GetValue(dialog)) return;
            Button exclusive = sPrcExclusive.GetValue(dialog) as Button, confirm = sPrcConfirm.GetValue(dialog) as Button;
            if (exclusive == null || confirm == null) return;
            bool on = ShortcutOn("venuerentprice");
            if (picked.Cost <= 0)
            {
                // EA sets the button only for a lot with a fee: a venue too dear, picked before, leaves it switched off
                if (confirm.Enabled) return;
                PatchCounters()[on ? kPrcFreeFixed : kPrcFreeWould]++;
                if (on) confirm.Enabled = true;
                return;
            }
            if (!exclusive.Visible || !exclusive.Selected) return;
            PatchCounters()[on ? kPrcVenFixed : kPrcVenWould]++;
            // EA's handler looks at the box and the chosen venue only, and writes the price and the button
            if (on) ((PrcClick)Bind(typeof(PrcClick), dialog, sPrcTick))(null, null);
        }

        // ---- roundfunds
        // The Sims who can be served and are paid for, as EA's delivery picks them. Babies and toddlers are left out: we do not know that they
        // take a glass, and a family that can pay must not be refused.
        static int PrcServed(Proprietor keeper)
        {
            int n = 0;
            foreach (Sim s in keeper.GetDefaultSimsForDelivery(true))
            {
                if (s == null || s.SimDescription == null || s.SimDescription.CreatedSim == null || s.SimDescription.ToddlerOrBelow) continue;
                if (keeper.RoleGivingObject != null && s.LotCurrent != keeper.RoleGivingObject.LotCurrent) continue;
                if (s.OccupationAsPerformanceCareer != null && s.OccupationAsPerformanceCareer.IsPerformingAShow) continue;
                if (Sims3.Gameplay.Passport.Passport.IsPassportSim(s)) continue;
                n++;
            }
            return n;
        }

        public class PrcRoundHook
        {
            public bool Hook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!Orig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                try
                {
                    int price = ShowStage.kCostPerDrink, funds = a.FamilyFunds;
                    if (funds >= price * target.LotCurrent.GetSimsCount()) return true;  // enough for everybody
                    Proprietor keeper = target.SimDescription.AssignedRole as Proprietor;
                    if (keeper == null) return true;
                    if (funds >= price * PrcServed(keeper)) { PatchCounters()[kPrcRndEnough]++; return true; }
                    bool on = ShortcutOn("roundfunds");
                    PatchCounters()[on ? kPrcRndFixed : kPrcRndWould]++;
                    if (!on) return true;
                    greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString("Gameplay/Actors/Sim/TipServerGenerous:CantPayForTip", a));
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrcRndErr]++; return true; }
            }
            public bool Orig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- toyovenfunds
        public class PrcToyHook
        {
            public bool Hook(Sim a, ToyOven target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!Orig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                try
                {
                    object me = this;
                    if ((Recipe.MealQuantity)sPrcMeal.GetValue(me) != Recipe.MealQuantity.Group) return true;
                    // rows without a path show no price: "Continue", and the only recipe of a beginner without Ambitions
                    string[] path = sPrcPath.GetValue(me) as string[];
                    Recipe recipe = sPrcRecipe.GetValue(me) as Recipe;
                    if (recipe == null || path == null || path.Length == 0 || a.FamilyFunds >= ToyOven.Bake.GetGroupServingCost(recipe)) return true;
                    if (target.GetContainedObject((Slot)sPrcOven.GetValue(null)) != null) return true;  // a plate in the oven is finished for nothing
                    bool on = ShortcutOn("toyovenfunds");
                    PatchCounters()[on ? kPrcToyFixed : kPrcToyWould]++;
                    if (!on) return true;
                    greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(Localization.LocalizeString("Gameplay/Objects/CookingObjects/Food:NotEnoughMoney"));
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrcToyErr]++; return true; }
            }
            public bool Orig(Sim a, ToyOven target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- bribeexact
        public class PrcBribeHook
        {
            public bool Hook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (Orig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return true;
                object me = this;
                float amount = 0f;
                bool changed = false;
                try
                {
                    amount = (float)sPrcBribe.GetValue(me);
                    int funds = a.FamilyFunds;
                    // EA shows and takes the whole number
                    if (amount < 1f || funds != (int)amount) return false;
                    // EA's test once more, as if the bribe were one less: every other condition stays EA's
                    GreyedOutTooltipCallback why = null;
                    sPrcBribe.SetValue(me, (float)(funds - 1));
                    changed = true;
                    bool ok = Orig(a, target, isAutonomous, ref why);
                    if (!ok && why == null) return false;
                    bool on = ShortcutOn("bribeexact");
                    PatchCounters()[on ? kPrcBriFixed : kPrcBriWould]++;
                    if (!on) return false;
                    greyedOutTooltipCallback = why;
                    return ok;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPrcBriErr]++; return false; }
                finally { if (changed) sPrcBribe.SetValue(me, amount); }
            }
            public bool Orig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- boardingfunds
        public class PrcBoardHook
        {
            public void Hook()
            {
                object me = this;
                if (!PrcBoardAsked(me as BoardingSchool.PhoneCallBoardingSchoolNeedMoney)) Orig();
            }
            public void Orig() { }
        }

        // True: the call was answered here. The sum and the answer are not visible from outside EA's method, so a family that may not have the
        // money is asked here, with EA's question, sum and consequences. Every other family stays with EA's method.
        static bool PrcBoardAsked(BoardingSchool.PhoneCallBoardingSchoolNeedMoney call)
        {
            bool asked = false;
            try
            {
                BoardingSchool.BoardingSchoolData school;
                if (call == null || call.Actor == null || call.Target == null || call.Actor.BoardingSchool == null
                    || !BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.TryGetValue(call.Actor.BoardingSchool.CurrentSchoolType, out school)) return false;
                int from = school.PhoneCallNeedMoneyMin, to = school.PhoneCallNeedMoneyMax;
                if (call.Target.FamilyFunds >= Math.Max(from, to)) return false;  // EA reads the range the wrong way round without boardingschoolmoney
                if (!ShortcutOn("boardingfunds")) { PatchCounters()[kPrcBrdWould]++; return false; }
                LongTermRelationship ltr = Relationship.Get(call.Target.SimDescription, call.Actor, true).LTR;
                float yes = (int)sPrcYes.GetValue(null), no = (int)sPrcNo.GetValue(null);
                int sum = RandomUtil.GetInt(from, to);
                string text = Localization.LocalizeGenderString(school.PhoneCallNeedMoneyKey, call.Actor, call.Target, sum);
                string ok = Localization.LocalizeString("Gameplay/ChildAndTeenUpdates/BoardingSchool/EnrollmentConfirmation:YesText");
                string refuse = Localization.LocalizeString("Gameplay/ChildAndTeenUpdates/BoardingSchool/EnrollmentConfirmation:NoText");
                asked = true;  // from here on EA's method must not ask a second time
                bool given = TwoButtonDialog.Show(text, ok, refuse);
                if (given && call.Target.FamilyFunds >= sum)
                {
                    call.Target.ModifyFunds(-sum);
                    ltr.UpdateLiking(yes);
                    return true;
                }
                ltr.UpdateLiking(no);
                if (!given) return true;
                PatchCounters()[kPrcBrdFixed]++;
                call.Target.ShowTNSIfSelectable(Localization.LocalizeString(call.Target.IsFemale, "Gameplay/Interactions/InteractionInstance:CantAfford"), StyledNotification.NotificationStyle.kGameMessageNegative, ObjectGuid.InvalidObjectGuid, call.Target.ObjectId);
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kPrcBrdErr]++; return asked; }
        }
    }
}
