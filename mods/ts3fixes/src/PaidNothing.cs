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
    //   that nobody uses. The meal is paid once it stands on the table. Food that is left, and a plate in use, stay: the waiter then puts the meal
    //   down elsewhere as in EA's game, and the guest gets up at once, takes it and pays. If nobody brings the meal any more, the wait ends at once.
    // tattoofunds: "Get Tattoo from..." shows a price but never asked for the money: the whole session ran, nothing was drawn, and it counted as
    //   a success. Now the row asks as EA's tattoo artist and self-tattoo rows do, with EA's text. If the money goes later, the session is no success.
    // Counters: synthwaiter [117056] old plate taken for the meal (off), [117057] not taken, [117058] errors, [117059] meal paid but not on the table
    //   (off), [117060] not paid there, [117061] old plates cleared, [117062] chair with a free place chosen instead of EA's,
    //   [117068] guest takes and pays the meal put down elsewhere, [117069] wait ended because nobody brings the meal; tattoofunds [117063] row
    //   offered without the money (off), [117064] refused, [117065] errors, [117066] unpaid session was a success (off), [117067] was none.
    public static partial class Fixes
    {
        const int kPdnOldWould = 117056, kPdnOldFixed = 117057, kPdnMealErr = 117058, kPdnPaidWould = 117059, kPdnPaidFixed = 117060, kPdnCleared = 117061, kPdnSeat = 117062;
        const int kPdnRowWould = 117063, kPdnRowFixed = 117064, kPdnTatErr = 117065, kPdnRunWould = 117066, kPdnRunFixed = 117067;
        const int kPdnFetched = 117068, kPdnNobody = 117069;
        const BindingFlags kPdnAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        const string kPdnTopic = "Got a Tattoo";

        static FieldInfo sPdnMaxWait, sPdnTatDone;
        static Type sPdnGetTattoo;

        // One wait for a meal: what stood at the place when it began, who brings the meal, and the meal when it was put down elsewhere.
        class PdnWait { public FutureFoodSynthesizer.WaitForFood Order; public IGameObject Old, Elsewhere; public Sims3.Gameplay.Objects.FoodObjects.Recipe Recipe; public Sim Waiter; public bool Counted; }
        // One tattoo session that could not be paid.
        class PdnUnpaid { public InteractionInstance Session; public bool HadTopic; }
        static readonly List<PdnWait> sPdnWaits = new List<PdnWait>();
        static IGameObject sPdnServed;  // the last meal put at its place, until its guest has seen it
        static ulong sPdnServedTo;
        static readonly List<PdnUnpaid> sPdnUnpaid = new List<PdnUnpaid>();

        static void PdnForget(object sender, EventArgs e) { sPdnWaits.Clear(); sPdnUnpaid.Clear(); sPdnServed = null; }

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
        static Slot PdnPlace(FutureFoodSynthesizer.WaitForFood order) { return ((FutureFoodSynthesizer.WaitForFood.Definition)order.InteractionDefinition).mFoodSlotForOrder; }

        // The first look of a wait notes what stands at the place: the waiter still has to make the meal and walk.
        static PdnWait PdnWaitOf(FutureFoodSynthesizer.WaitForFood order, IGameObject there)
        {
            foreach (PdnWait w in sPdnWaits) if (ReferenceEquals(w.Order, order)) return w;
            sPdnWaits.RemoveAll(PdnWaitOver);
            PdnWait n = new PdnWait();
            n.Order = order;
            if (!ReferenceEquals(there, sPdnServed) || order.InstanceActor.SimDescription.SimDescriptionId != sPdnServedTo) n.Old = there;
            sPdnWaits.Add(n);
            return n;
        }

        static bool PdnWaitOver(PdnWait w)
        {
            Sim s = w.Order.InstanceActor;
            return s == null || s.HasBeenDestroyed || !ReferenceEquals(s.CurrentInteraction, w.Order);
        }

        // Has this Sim the order for the meal of this place, at the synthesizer or on the way to the table?
        static bool PdnHasOrder(Sim s, TableDining table, Slot place)
        {
            if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) return false;
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
            {
                if (i == null) continue;
                FutureFoodSynthesizer.TakeFoodToTable.Definition take = i.InteractionDefinition as FutureFoodSynthesizer.TakeFoodToTable.Definition;
                if (take != null) { if (ReferenceEquals(i.Target, table) && take.mFoodSlotForOrder == place) return true; continue; }
                FutureFoodSynthesizer.SynthesizerOrder.Definition make = i.InteractionDefinition as FutureFoodSynthesizer.SynthesizerOrder.Definition;
                if (make != null && make.mOrderingFromWaiter && ReferenceEquals(make.mTableThatOrdered, table) && make.mFoodSlotForOrder == place) return true;
            }
            return false;
        }

        static bool PdnComing(PdnWait w)
        {
            TableDining table = w.Order.Target;
            Slot place = PdnPlace(w.Order);
            if (PdnHasOrder(w.Waiter, table, place)) return true;
            w.Waiter = null;
            foreach (Sim s in table.LotCurrent.GetObjects<Sim>())
                if (PdnHasOrder(s, table, place)) { w.Waiter = s; return true; }
            return false;
        }

        // The waiter put the meal down elsewhere: its guest gets up for it and pays as for a served one. EA's own order to eat, as after a served meal.
        static bool PdnFetch(PdnWait w)
        {
            IGameObject meal = w.Elsewhere;
            w.Elsewhere = null;
            Sim guest = w.Order.InstanceActor;
            if (meal == null || meal.HasBeenDestroyed || !meal.InWorld || meal.Parent is Sim) return false;
            InteractionInstance eat = Eat.Singleton.CreateInstance(meal, guest, guest.InheritedPriority(), true, true);
            if (eat == null || !guest.InteractionQueue.PushAsContinuation(eat, false)) return false;
            if (!w.Recipe.IsSnack) guest.ModifyFunds(-w.Recipe.VenueValue);
            PatchCounters()[kPdnFetched]++;
            return true;
        }

        public class PdnWaitHook
        {
            public void Hook(StateMachineClient smc, InteractionInstance.LoopData ld)
            {
                bool ours = false;
                try
                {
                    FutureFoodSynthesizer.WaitForFood self = (FutureFoodSynthesizer.WaitForFood)(object)this;
                    IGameObject there = self.Target.GetContainedObject(PdnPlace(self));
                    PdnWait w = PdnWaitOf(self, there);
                    bool on = ShortcutOn("synthwaiter"), old = there is PreparedFood && ReferenceEquals(there, w.Old);
                    if (old && !w.Counted) { w.Counted = true; PatchCounters()[on ? kPdnOldFixed : kPdnOldWould]++; }
                    if (there is PreparedFood && !old) { if (ReferenceEquals(there, sPdnServed)) sPdnServed = null; }
                    else if (on)
                    {
                        // EA's other way out of the wait, without the old plate taken for the meal
                        ours = true;
                        if (PdnFetch(w) || ld.mLifeTime > (float)sPdnMaxWait.GetValue(null)) self.InstanceActor.AddExitReason(ExitReason.Finished);
                        else if (!PdnComing(w)) { PatchCounters()[kPdnNobody]++; self.InstanceActor.AddExitReason(ExitReason.Finished); }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kPdnMealErr]++; ours = false; }
                if (!ours) Orig(smc, ld);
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

        // The meal was not served: tell the guest who still waits for it at that place where it is.
        static void PdnTell(ulong guest, FutureFoodSynthesizer.TakeFoodToTable order, FutureFoodSynthesizer.TakeFoodToTable.Definition def, IGameObject meal)
        {
            if (meal == null) return;
            foreach (PdnWait w in sPdnWaits)
            {
                if (PdnWaitOver(w) || !ReferenceEquals(w.Order.Target, order.Target) || PdnPlace(w.Order) != def.mFoodSlotForOrder || w.Order.InstanceActor.SimDescription.SimDescriptionId != guest) continue;
                w.Elsewhere = meal;
                w.Recipe = def.mChosenRecipe;
                return;
            }
        }

        public class PdnServeHook
        {
            public bool Hook()
            {
                FutureFoodSynthesizer.TakeFoodToTable self = (FutureFoodSynthesizer.TakeFoodToTable)(object)this;
                FutureFoodSynthesizer.TakeFoodToTable.Definition def = self.InteractionDefinition as FutureFoodSynthesizer.TakeFoodToTable.Definition;
                ulong guest = def == null ? 0 : def.mSimWhoOrderedFood;
                bool on = guest != 0 && ShortcutOn("synthwaiter"), served = false;
                IGameObject meal = null;
                if (on)
                {
                    try { meal = self.Actor.GetObjectInRightHand(); PdnClear(self.Target, def.mFoodSlotForOrder); }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kPdnMealErr]++; }
                    def.mSimWhoOrderedFood = 0;  // EA takes the money before it looks at the place; without a guest it takes none
                }
                try { served = Orig(); }
                finally { if (on) def.mSimWhoOrderedFood = guest; }
                try
                {
                    if (served) { if (on) { sPdnServed = meal; sPdnServedTo = guest; PdnCharge(guest, self, def); } }
                    else if (guest != 0)
                    {
                        if (self.Target.GetContainedObject(def.mFoodSlotForOrder) != null) PatchCounters()[on ? kPdnPaidFixed : kPdnPaidWould]++;
                        if (on) PdnTell(guest, self, def, meal);
                    }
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
