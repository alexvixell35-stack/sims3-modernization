using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.InteractionsShared;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Appliances;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;

namespace Ts3Fixes
{
    // docs/12326: money for nothing. Both ON by default, read per call. [verified, decompiled]
    //
    // synthwaiter: a meal ordered from the waiter of a food synthesizer. The guest took whatever food stood at the place for the meal, an old used
    //   plate too, and the waiter took the money and put the meal elsewhere, because the place was taken. Now a guest who has to sit down prefers a
    //   chair whose place is free, waits for something that was not there when the wait began, and the waiter clears an old plate without food
    //   that nobody uses. The meal is paid once it stands on the table. Food that is left, and a plate in use, stay.
    // tattoofunds: "Get Tattoo from..." shows a price but never asked for the money: the whole session ran, nothing was drawn, and it counted as
    //   a success. Now the row asks as EA's tattoo artist and self-tattoo rows do, with EA's text. If the money goes later, the session is no success.
    // Counters: synthwaiter [117056] old plate taken for the meal (off), [117057] not taken, [117058] errors, [117059] meal paid but not on the table
    //   (off), [117060] not paid, [117061] old plates cleared, [117062] chair with a free place chosen instead of EA's; tattoofunds [117063] row
    //   offered without the money (off), [117064] refused, [117065] errors, [117066] unpaid session was a success (off), [117067] was none.
    public static partial class Fixes
    {
        const int kPdnOldWould = 117056, kPdnOldFixed = 117057, kPdnMealErr = 117058, kPdnPaidWould = 117059, kPdnPaidFixed = 117060, kPdnCleared = 117061, kPdnSeat = 117062;
        const int kPdnRowWould = 117063, kPdnRowFixed = 117064, kPdnTatErr = 117065, kPdnRunWould = 117066, kPdnRunFixed = 117067;
        const BindingFlags kPdnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string kPdnTopic = "Got a Tattoo";

        static FieldInfo sPdnMaxWait, sPdnTatDone;
        static Type sPdnGetTattoo;

        // One wait for a meal: what stood at the place when it began.
        class PdnWait { public InteractionInstance Order; public IGameObject Old; public bool Counted; }
        // One tattoo session that could not be paid.
        class PdnUnpaid { public InteractionInstance Session; public bool HadTopic; }
        static readonly List<PdnWait> sPdnWaits = new List<PdnWait>();
        static readonly List<PdnUnpaid> sPdnUnpaid = new List<PdnUnpaid>();

        static void PdnForget(object sender, EventArgs e) { sPdnWaits.Clear(); sPdnUnpaid.Clear(); }

        // Nothing may leave this step: an exception here would keep every later fix out
        static void ApplyPaidNothing()
        {
            try { ApplyPaidNothingHooks(); }
            catch (Exception e) { AppliedLog().Add("paidnothing: " + e.Message); }
        }

        static void ApplyPaidNothingHooks()
        {
            World.OnWorldQuitEventHandler -= PdnForget;
            World.OnWorldQuitEventHandler += PdnForget;

            sPdnMaxWait = typeof(FutureFoodSynthesizer).GetField("kMaxWaitTimeForFood", kPdnAll);
            if (sPdnMaxWait == null) AppliedLog().Add("synthwaiter: an EA member was not found, not patched");
            else
            {
                Patch(typeof(FutureFoodSynthesizer), "FindOpenChair", new Type[] { typeof(Lot) }, typeof(PdnChairHook), "Hook", "Orig");
                Patch(typeof(FutureFoodSynthesizer), "FindChairAtTableAndSit", new Type[] { typeof(Sim), typeof(TableDining) }, typeof(PdnSitHook), "Hook", "Orig");
                Patch(typeof(FutureFoodSynthesizer.WaitForFood), "WaitForFoodLoopCallback", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(PdnWaitHook), "Hook", "Orig");
                Patch(typeof(FutureFoodSynthesizer.TakeFoodToTable), "Run", Type.EmptyTypes, typeof(PdnServeHook), "Hook", "Orig");
            }

            Type from = typeof(TattooChair).GetNestedType("GetTattooFrom", kPdnAll), def = from == null ? null : from.GetNestedType("Definition", kPdnAll);
            sPdnGetTattoo = typeof(TattooChair).GetNestedType("GetTattoo", kPdnAll);
            if (sPdnGetTattoo != null) sPdnTatDone = sPdnGetTattoo.GetField("mIsSuccess", kPdnAll);
            if (def == null || sPdnTatDone == null) { AppliedLog().Add("tattoofunds: an EA member was not found, not patched"); return; }
            Patch(def, "Test", new Type[] { typeof(Sim), typeof(TattooChair), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(PdnTattooTestHook), "Hook", "Orig");
            Patch(typeof(TattooChair), "TryDeductFunds", new Type[] { typeof(Sim), typeof(Sim) }, typeof(PdnTattooPayHook), "Hook", "Orig");
            Patch(typeof(TattooChair), "PlayTraitBasedReactions", new Type[] { typeof(Sim), typeof(Sim), typeof(bool) }, typeof(PdnTattooEndHook), "Hook", "Orig");
        }

        // ---- synthwaiter: the chair
        static bool PdnPlaceFree(TableDining table, IGameObject chair)
        {
            if (table == null || chair == null) return false;
            Slot place = table.GetFoodSlotInFrontOfChair(chair);
            return place != Slot.None && table.GetContainedObject(place) == null;
        }

        public class PdnChairHook
        {
            public static ChairDining Hook(Lot lot)
            {
                ChairDining chair = Orig(lot);
                try
                {
                    if (!ShortcutOn("synthwaiter") || lot == null || chair != null && PdnPlaceFree(chair.Parent as TableDining, chair)) return chair;
                    List<ChairDining> free = new List<ChairDining>();
                    foreach (ChairDining c in lot.GetObjects<ChairDining>())
                        if (c != null && !((ISittable)c).BeingUsed && PdnPlaceFree(c.Parent as TableDining, c)) free.Add(c);
                    if (free.Count == 0) return chair;
                    PatchCounters()[kPdnSeat]++;
                    return free[RandomUtil.GetInt(free.Count - 1)];
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPdnMealErr]++; return chair; }
            }
            public static ChairDining Orig(Lot lot) { return null; }
        }

        // The first open chair of this table whose place is free; null: EA's own choice has a free place already, or there is no better one.
        static GameObject PdnBetterChair(TableDining table)
        {
            bool first = true;
            foreach (SlotPair p in table.FoodSlotPairs)
            {
                ISittable seat = table.GetContainedObject(p.ChairSlot) as ISittable;
                if (seat == null || seat.BeingUsed) continue;
                if (table.GetContainedObject(p.FoodSlot) == null) return first ? null : seat as GameObject;
                first = false;
            }
            return null;
        }

        public class PdnSitHook
        {
            public static bool Hook(Sim actor, TableDining table)
            {
                GameObject chair = null;
                try { if (ShortcutOn("synthwaiter") && actor != null && table != null && !(actor.Posture is SittingPosture)) chair = PdnBetterChair(table); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPdnMealErr]++; chair = null; }
                if (chair == null) return Orig(actor, table);
                PatchCounters()[kPdnSeat]++;
                return Sit.Singleton.CreateInstance(chair, actor, actor.InheritedPriority(), false, false).RunInteraction();
            }
            public static bool Orig(Sim actor, TableDining table) { return false; }
        }

        // ---- synthwaiter: the wait
        // The first look of a wait notes what stands at the place: the waiter still has to make the meal and walk.
        static PdnWait PdnWaitOf(InteractionInstance order, IGameObject there)
        {
            foreach (PdnWait w in sPdnWaits) if (ReferenceEquals(w.Order, order)) return w;
            sPdnWaits.RemoveAll(PdnWaitOver);
            PdnWait n = new PdnWait();
            n.Order = order;
            n.Old = there;
            sPdnWaits.Add(n);
            return n;
        }

        static bool PdnWaitOver(PdnWait w)
        {
            Sim s = w.Order.InstanceActor;
            return s == null || s.HasBeenDestroyed || !ReferenceEquals(s.CurrentInteraction, w.Order);
        }

        public class PdnWaitHook
        {
            public void Hook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                bool old = false;
                try
                {
                    FutureFoodSynthesizer.WaitForFood self = (FutureFoodSynthesizer.WaitForFood)(object)this;
                    IGameObject there = self.Target.GetContainedObject(((FutureFoodSynthesizer.WaitForFood.Definition)self.InteractionDefinition).mFoodSlotForOrder);
                    PdnWait w = PdnWaitOf(self, there);
                    if (there is PreparedFood && ReferenceEquals(there, w.Old))
                    {
                        old = ShortcutOn("synthwaiter");
                        if (!w.Counted) { w.Counted = true; PatchCounters()[old ? kPdnOldFixed : kPdnOldWould]++; }
                        // EA's other way out of the wait
                        if (old && ld.mLifeTime > (float)sPdnMaxWait.GetValue(null)) self.InstanceActor.AddExitReason(ExitReason.Finished);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPdnMealErr]++; old = false; }
                if (!old) Orig(smc, ld);
            }
            public void Orig(StateMachineClient smc, InteractionInstance.LoopData ld) { }
        }

        // ---- synthwaiter: the waiter
        // A used plate at the place: no food left and in nobody's use. EA's own way to throw it away.
        static void PdnClear(TableDining table, Slot place)
        {
            PreparedFood plate = table.GetContainedObject(place) as PreparedFood;
            if (plate == null || plate.InUse || plate.HasFoodLeft()) return;
            plate.ThrowAwayImmediately();
            PatchCounters()[kPdnCleared]++;
        }

        // The guest pays under EA's conditions: here on this lot, and not for a snack.
        static void PdnCharge(ulong guest, FutureFoodSynthesizer.TakeFoodToTable order, FutureFoodSynthesizer.TakeFoodToTable.Definition def)
        {
            SimDescription d = SimDescription.Find(guest);
            if (d != null && d.CreatedSim != null && d.CreatedSim.LotCurrent == order.Target.LotCurrent && !def.mChosenRecipe.IsSnack)
                d.CreatedSim.ModifyFunds(-def.mChosenRecipe.VenueValue);
        }

        public class PdnServeHook
        {
            public bool Hook()
            {
                FutureFoodSynthesizer.TakeFoodToTable self = (FutureFoodSynthesizer.TakeFoodToTable)(object)this;
                FutureFoodSynthesizer.TakeFoodToTable.Definition def = self.InteractionDefinition as FutureFoodSynthesizer.TakeFoodToTable.Definition;
                ulong guest = def == null ? 0 : def.mSimWhoOrderedFood;
                bool on = guest != 0 && ShortcutOn("synthwaiter"), served = false;
                if (on)
                {
                    try { PdnClear(self.Target, def.mFoodSlotForOrder); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPdnMealErr]++; }
                    def.mSimWhoOrderedFood = 0;  // EA takes the money before it looks at the place; without a guest it takes none
                }
                try { served = Orig(); }
                finally { if (on) def.mSimWhoOrderedFood = guest; }
                try
                {
                    if (served) { if (on) PdnCharge(guest, self, def); }
                    else if (guest != 0 && self.Target.GetContainedObject(def.mFoodSlotForOrder) != null) PatchCounters()[on ? kPdnPaidFixed : kPdnPaidWould]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPdnMealErr]++; }
                return served;
            }
            public bool Orig() { return false; }
        }

        // ---- tattoofunds
        static string PdnNoMoney() { return Localization.LocalizeString("Gameplay/Objects/HobbiesSkills/TattooChair:InsufficientFunds"); }

        public class PdnTattooTestHook
        {
            public bool Hook(Sim a, TattooChair target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                if (!Orig(a, target, isAutonomous, ref greyedOutTooltipCallback)) return false;
                try
                {
                    // EA takes money from the played family only
                    if (a == null || !a.IsSelectable || a.FamilyFunds >= Tattooing.kCostTattooFromSim) return true;
                    bool on = ShortcutOn("tattoofunds");
                    PatchCounters()[on ? kPdnRowFixed : kPdnRowWould]++;
                    if (!on) return true;
                    greyedOutTooltipCallback = InteractionInstance.CreateTooltipCallback(PdnNoMoney());
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPdnTatErr]++; return true; }
            }
            public bool Orig(Sim a, TattooChair target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class PdnTattooPayHook
        {
            public bool Hook(Sim giver, Sim receiver)
            {
                bool paid = Orig(giver, receiver);
                try
                {
                    // the self-tattoo has no such end
                    if (paid || receiver == null || giver == receiver || receiver.CurrentInteraction == null || receiver.CurrentInteraction.GetType() != sPdnGetTattoo) return paid;
                    bool on = ShortcutOn("tattoofunds");
                    PatchCounters()[on ? kPdnRunFixed : kPdnRunWould]++;
                    if (!on) return paid;
                    PdnUnpaid u = new PdnUnpaid();
                    u.Session = receiver.CurrentInteraction;
                    u.HadTopic = ActiveTopic.HasTopic(receiver, kPdnTopic);
                    if (sPdnUnpaid.Count > 16) sPdnUnpaid.Clear();  // sessions broken off before their end; our own number
                    sPdnUnpaid.Add(u);
                    receiver.ShowTNSIfSelectable(PdnNoMoney(), StyledNotification.NotificationStyle.kGameMessageNegative, giver.ObjectId, receiver.ObjectId);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPdnTatErr]++; }
                return paid;
            }
            public bool Orig(Sim giver, Sim receiver) { return false; }
        }

        // EA asks this right before the "Thank": the session that was not paid has no tattoo to be glad or angry about, and no topic.
        static bool PdnEndUnpaid(Sim receiver)
        {
            if (sPdnUnpaid.Count == 0 || receiver == null || receiver.CurrentInteraction == null) return false;
            for (int i = 0; i < sPdnUnpaid.Count; i++)
            {
                PdnUnpaid u = sPdnUnpaid[i];
                if (!ReferenceEquals(u.Session, receiver.CurrentInteraction)) continue;
                sPdnUnpaid.RemoveAt(i);
                sPdnTatDone.SetValue(u.Session, false);
                if (!u.HadTopic) ActiveTopic.RemoveTopicFromSim(receiver, kPdnTopic);
                return true;
            }
            return false;
        }

        public class PdnTattooEndHook
        {
            public static void Hook(Sim actor, Sim target, bool success)
            {
                try { if (PdnEndUnpaid(actor)) return; }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPdnTatErr]++; }
                Orig(actor, target, success);
            }
            public static void Orig(Sim actor, Sim target, bool success) { }
        }
    }
}
