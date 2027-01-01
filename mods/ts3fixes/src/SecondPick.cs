using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Pools;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.UI;

namespace Ts3Fixes
{
    // The one that was picked cannot do it, another could (docs/12680). Six switches, all ON by default (EA bug fixes). No tuning change, nothing new in a save.
    // [verified, decompiled]. Counters: would (off) / done (on) / errors.
    //
    //   askawake        [122130-122132] "Ask Permission to Ride" goes to the nearest of the horse's family who can answer, not to one who sleeps
    //   freestation     [122140-122142] the salon stylist's makeover takes a free styling station when the nearest is taken, when ordered and once more after the walk
    //   freepethouse    [122150-122152] two pets go to a free pet house when another pet is in the nearest
    //   coolnesspets    [122160-122162] "Ask to Endorse Coolness" does not offer pets
    //   cakelittleones  [122170-122172] a couple at the wedding cake waits for guests only when somebody there can be a guest
    //   caughtworker    [122180-122182] caught in a building while the partner works there: the rest of EA's step runs
    public static partial class Fixes
    {
        const int kSckAsk = 122130, kSckStation = 122140, kSckHouse = 122150, kSckCool = 122160, kSckCake = 122170, kSckCaught = 122180;
        const BindingFlags kSckAll = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        delegate bool SckPush(Sim customer, Sim stylist, InteractionPriority priority, bool autonomous, bool cancellable);

        static readonly Type sSckNpcRun = typeof(StylingStation).GetNestedType("GetNpcStylistMakeover", kSckAll), sSckCut = typeof(WeddingCake).GetNestedType("CutWeddingCake", kSckAll);
        static readonly MethodInfo sSckPush = typeof(StylingStation).GetMethod("PushStylistMakeover", kSckAll);
        static readonly FieldInfo sSckJoined = sSckCut == null ? null : sSckCut.GetField("HasPartnerJoined", kSckAll), sSckGuests = sSckCut == null ? null : sSckCut.GetField("AreGuestPresent", kSckAll);
        static readonly List<WeakReference> sSckOrders = new List<WeakReference>();  // makeovers ordered on the stylist herself: there the game chose the station
        static InteractionInstance sSckVisit;  // caughtworker: the visit whose partner is set aside until EA's message, same step
        static Sim sSckPartner;
        static bool sSckNoteOn;  // the hook that gives the partner back is in: without it nobody is set aside

        static void ApplySecondPick()
        {
            try { ApplySecondPickHooks(); }
            catch (Exception e) { AppliedLog().Add("secondpick: " + e.Message); }
        }

        static void ApplySecondPickHooks()
        {
            Patch(typeof(BorrowHorseSituation.AskForPermissionToRideHorse), "GetClosestSimInHorseHousehold", new Type[] { typeof(Sim), typeof(Sim) }, typeof(SckAskHook), "AskHook", "AskOrig");
            if (sSckNpcRun == null || sSckPush == null) AppliedLog().Add("freestation: EA's order not found");
            else
            {
                Patch(sSckNpcRun, "Run", Type.EmptyTypes, typeof(SckStationHook), "OrderHook", "OrderOrig");
                Patch(typeof(StylingStation.GetMakeover), "Run", Type.EmptyTypes, typeof(SckStationHook), "SitHook", "SitOrig");
            }
            Patch(typeof(SocialCallback), "OnPetWoohooAccepted", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(SckHouseHook), "HouseHook", "HouseOrig");
            Patch(typeof(Sim.AskToEndorseCoolness.Definition), "TargetHasIntroducableFriends", new Type[] { typeof(Sim), typeof(Sim) }, typeof(SckCoolHook), "AnyHook", "AnyOrig");
            Patch(typeof(Sim.AskToEndorseCoolness.Definition), "BuildIntroducableList", new Type[] { typeof(Sim), typeof(Sim) }, typeof(SckCoolHook), "ListHook", "ListOrig");
            if (sSckJoined == null || sSckGuests == null) AppliedLog().Add("cakelittleones: EA's order not found");
            else Patch(sSckCut, "CutCakeDelegate", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(SckCakeHook), "WaitHook", "WaitOrig");
            // the four-argument form, the one EA's step calls: the shorter ones call it, never the other way round
            Patch(typeof(Sim), "ShowTNSIfSelectable", new Type[] { typeof(string), typeof(StyledNotification.NotificationStyle), typeof(ObjectGuid), typeof(ObjectGuid) }, typeof(SckCaughtHook), "NoteHook", "NoteOrig");
            sSckNoteOn = EpSwapCount(typeof(SckCaughtHook)) == 1;
            Patch(typeof(Sim), "SwitchToOutfitWithoutSpin", new Type[] { typeof(OutfitCategories) }, typeof(SckCaughtHook), "DressHook", "DressOrig");
        }

        // ---- askawake ------------------------------------------------------------------------------------------------------
        // borrowhorse (PetOrders.cs, #2006) hooks the same method for a swimmer. Whichever hook is the outer one: what comes out of this one neither sleeps nor
        // swims, so the other passes it on; and when the other one chose a sleeper, this one chooses again.

        static bool SckAnswers(Sim s) { return !s.IsSleeping && !(s.Posture is SwimmingInPool); }

        public class SckAskHook
        {
            public static Sim AskHook(Sim rider, Sim horse)
            {
                Sim nearest = AskOrig(rider, horse);
                try
                {
                    if (nearest == null || SckAnswers(nearest)) return nearest;
                    bool on = ShortcutOn("askawake");
                    if (!on) { if (nearest.IsSleeping) PatchCounters()[kSckAsk]++; return nearest; }
                    Sim other = null;
                    float best = float.MaxValue;
                    bool asleep = nearest.IsSleeping;
                    List<Sim> family = horse.Household.Sims;
                    for (int i = 0; i < family.Count; i++)
                    {
                        Sim s = family[i];
                        if (s.LotCurrent != horse.LotCurrent || !s.SimDescription.TeenOrAbove) continue;
                        if (s.IsSleeping) asleep = true;
                        if (!SckAnswers(s)) continue;
                        float d = rider.GetDistanceToObjectSquared(s);
                        if (d < best) { best = d; other = s; }
                    }
                    if (!asleep) return nearest;  // only a swimmer: borrowhorse's case
                    PatchCounters()[kSckAsk + 1]++;
                    return other;  // null: EA's own "nobody around to ask"
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSckAsk + 2]++; }
                return nearest;
            }
            public static Sim AskOrig(Sim rider, Sim horse) { return null; } // AskForPermissionToRideHorse.GetClosestSimInHorseHousehold
        }

        // ---- freestation ---------------------------------------------------------------------------------------------------

        // EA's own test at the station: nobody on it, or only the stylist.
        static bool SckTaken(StylingStation s, Sim stylist) { return s.UseCount > 1 || (s.UseCount == 1 && !s.IsActorUsingMe(stylist)); }

        static StylingStation SckFreeStation(Lot lot, Sim near)
        {
            return GlobalFunctions.GetClosestObject<StylingStation>(Sims3.Gameplay.Queries.GetObjects<StylingStation>(lot), near, delegate(StylingStation s) { return !s.InUse; });
        }

        static bool SckMakeover(StylingStation on, InteractionInstance order, Sim customer, Sim stylist)
        {
            return ((SckPush)Bind(typeof(SckPush), on, sSckPush))(customer, stylist, order.GetPriority(), order.Autonomous, order.CancellableByPlayer);
        }

        static void SckRemember(Sim customer, Sim stylist)
        {
            for (int i = sSckOrders.Count - 1; i >= 0; i--) if (sSckOrders[i].Target == null) sSckOrders.RemoveAt(i);
            foreach (InteractionInstance i in customer.InteractionQueue.InteractionList)
            {
                StylingStation.GetMakeover m = i as StylingStation.GetMakeover;
                if (m != null && m.Styler == stylist && !SckOrdered(m, false)) { sSckOrders.Add(new WeakReference(m)); return; }
            }
        }

        static bool SckOrdered(InteractionInstance m, bool forget)
        {
            for (int i = sSckOrders.Count - 1; i >= 0; i--)
            {
                if (sSckOrders[i].Target != (object)m) continue;
                if (forget) sSckOrders.RemoveAt(i);
                return true;
            }
            return false;
        }

        static StylingStation sSckWatch;  // harness check only: the station whose order is looked at
        static string sSckWhy = "";

        static void SckNote(StylingStation.GetMakeover m, bool r)
        {
            if (sSckWatch == null || m.Target != sSckWatch) return;
            sSckWhy = "the order ended " + r + ", begun " + m.StandardEntryCalled + ", exit reason " + m.Actor.ExitReason + ", users " + m.Target.UseCount + ", "
                + (m.Actor.Position - m.Target.GetPositionOfSlot(Slot.RoutingSlot_0)).Length().ToString("0.0") + " m from the platform, other half " + (m.LinkedInteractionInstance != null);
        }

        public class SckStationHook
        {
            public bool OrderHook()
            {
                Interaction<Sim, Sim> me = (Interaction<Sim, Sim>)(object)this;
                try
                {
                    StylingStation nearest = GlobalFunctions.GetClosestObject<StylingStation>(Sims3.Gameplay.Queries.GetObjects<StylingStation>(me.Target.LotCurrent), me.Target);
                    StylingStation free = nearest != null && SckTaken(nearest, me.Target) ? SckFreeStation(me.Target.LotCurrent, me.Target) : null;
                    if (free != null)
                    {
                        if (ShortcutOn("freestation"))
                        {
                            bool pushed = SckMakeover(free, me, me.Actor, me.Target);
                            if (pushed) SckRemember(me.Actor, me.Target);
                            PatchCounters()[kSckStation + 1]++;
                            return pushed;
                        }
                        PatchCounters()[kSckStation]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSckStation + 2]++; }
                bool r = OrderOrig();
                if (r) SckRemember(me.Actor, me.Target);
                return r;
            }
            public bool OrderOrig() { return false; } // StylingStation.GetNpcStylistMakeover.Run

            // Taken while the customer walked there. The second order is not remembered, so it happens once. A station the player clicked on himself is kept.
            public bool SitHook()
            {
                bool r = SitOrig();
                StylingStation.GetMakeover me = (StylingStation.GetMakeover)(object)this;
                SckNote(me, r);
                try
                {
                    if (!SckOrdered(me, true) || r || me.StandardEntryCalled || me.Styler == null || me.Styler.HasBeenDestroyed || me.Actor.HasExitReason() || !SckTaken(me.Target, me.Styler)) return r;
                    if ((me.Actor.Position - me.Target.GetPositionOfSlot(Slot.RoutingSlot_0)).LengthSqr() > 1f) return r;  // not at EA's platform slot: it failed for another reason
                    if (me.Styler.LotCurrent != me.Target.LotCurrent || !Styling.CanSimReceiveMakeover(me.Actor, me.Styler, me.Autonomous)) return r;
                    StylingStation free = SckFreeStation(me.Target.LotCurrent, me.Actor);
                    if (free == null) return r;
                    if (!ShortcutOn("freestation")) { PatchCounters()[kSckStation]++; return r; }
                    r = SckMakeover(free, me, me.Actor, me.Styler);
                    PatchCounters()[kSckStation + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSckStation + 2]++; }
                return r;
            }
            public bool SitOrig() { return false; } // StylingStation.GetMakeover.Run
        }

        // ---- freepethouse --------------------------------------------------------------------------------------------------

        static bool SckOthersIn(IPetHouse house, Sim a, Sim b)
        {
            foreach (Sim s in ((GameObject)house).ActorsUsingMe) if (s != a && s != b) return true;
            return false;
        }

        // EA's own choice, among these houses.
        static IPetHouse SckNearest(List<IPetHouse> houses, Sim actor)
        {
            return GlobalFunctions.GetClosestObject<IPetHouse>(houses, actor, false, true, false, actor.LotCurrent.RoomId, null, null);
        }

        public class SckHouseHook
        {
            public static void HouseHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance ii)
            {
                try
                {
                    List<IPetHouse> all = new List<IPetHouse>(actor.LotCurrent.GetObjects<IPetHouse>());
                    IPetHouse nearest = SckNearest(all, actor);
                    if (nearest != null && SckOthersIn(nearest, actor, target))
                    {
                        List<IPetHouse> free = new List<IPetHouse>();
                        for (int i = 0; i < all.Count; i++) if (!SckOthersIn(all[i], actor, target)) free.Add(all[i]);
                        IPetHouse other = SckNearest(free, actor);
                        if (other != null)
                        {
                            if (ShortcutOn("freepethouse"))
                            {
                                other.PushWoohoo(actor, target, ii.GetPriority(), ii.Autonomous, ii.CancellableByPlayer);
                                PatchCounters()[kSckHouse + 1]++;
                                return;
                            }
                            PatchCounters()[kSckHouse]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSckHouse + 2]++; }
                HouseOrig(actor, target, interaction, topic, ii);
            }
            public static void HouseOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance ii) { } // SocialCallback.OnPetWoohooAccepted
        }

        // ---- coolnesspets --------------------------------------------------------------------------------------------------

        public class SckCoolHook
        {
            public static bool AnyHook(Sim actor, Sim target)
            {
                bool any = AnyOrig(actor, target);
                if (!any) return false;
                try
                {
                    List<SimDescription> all = ListOrig(actor, target);
                    for (int i = 0; i < all.Count; i++) if (!all[i].IsPet) return true;
                    if (all.Count == 0) return true;
                    if (!ShortcutOn("coolnesspets")) { PatchCounters()[kSckCool]++; return true; }
                    PatchCounters()[kSckCool + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSckCool + 2]++; }
                return any;
            }
            public static bool AnyOrig(Sim actor, Sim target) { return false; } // AskToEndorseCoolness.Definition.TargetHasIntroducableFriends

            public static List<SimDescription> ListHook(Sim actor, Sim target)
            {
                List<SimDescription> all = ListOrig(actor, target);
                try
                {
                    if (all == null) return null;
                    bool on = ShortcutOn("coolnesspets");
                    for (int i = all.Count - 1; i >= 0; i--)
                    {
                        if (!all[i].IsPet) continue;
                        PatchCounters()[on ? kSckCool + 1 : kSckCool]++;
                        if (on) all.RemoveAt(i);
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSckCool + 2]++; }
                return all;
            }
            public static List<SimDescription> ListOrig(Sim actor, Sim target) { return null; } // AskToEndorseCoolness.Definition.BuildIntroducableList
        }

        // ---- cakelittleones ------------------------------------------------------------------------------------------------
        // The wait itself is the place, not SetPreWeddingCakeSituation: cakecutterfirst (WeddingCakeCut.cs, #2103) calls that one's original on its own way, and
        // a second hook there would only count when it was put in first. Here it does not matter.

        // Would the game's own test let anybody on the lot be a guest at this cake? One who films the wedding is not called, as in EA's call of the guests.
        static bool SckGuestThere(WeddingCake cake, Sim cutter)
        {
            Sim partner = cutter.Partner == null ? null : cutter.Partner.CreatedSim;
            foreach (Sim s in cake.LotCurrent.GetSims())
            {
                if (s == cutter || s == partner || s.SimDescription.ToddlerOrBelow) continue;
                if (s.InteractionQueue.HasInteractionOfType(WeddingCake.ParticipateInWedding.Singleton)) return true;  // comes or stands here
                if (s.InteractionQueue.HasInteractionOfType(VideoCamera.TakeHomeVideo.Singleton)) continue;
                if (WeddingCake.ParticipateInWedding.Singleton.CreateInstance(cake, s, new InteractionPriority(InteractionPriorityLevel.High), false, true).Test()) return true;
            }
            return false;
        }

        public class SckCakeHook
        {
            public void WaitHook(StateMachineClient smc, InteractionInstance.LoopData loopData)
            {
                try
                {
                    if ((bool)sSckJoined.GetValue(this) && (bool)sSckGuests.GetValue(this))
                    {
                        Interaction<Sim, WeddingCake> me = (Interaction<Sim, WeddingCake>)(object)this;
                        if (!SckGuestThere(me.Target, me.Actor))
                        {
                            bool on = ShortcutOn("cakelittleones");
                            PatchCounters()[on ? kSckCake + 1 : kSckCake]++;
                            if (on) sSckGuests.SetValue(this, false);
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSckCake + 2]++; }
                WaitOrig(smc, loopData);
            }
            public void WaitOrig(StateMachineClient smc, InteractionInstance.LoopData loopData) { } // WeddingCake.CutWeddingCake.CutCakeDelegate
        }

        // ---- caughtworker --------------------------------------------------------------------------------------------------
        // EA's step sits in a generic class (VisitRabbitHoleBase<T>.LoopDel), which is not patched. In order: caught, embarrassed, undressed (SwitchToOutfitWithoutSpin),
        // then the partner's visit, which is null for a partner at work, then the message (ShowTNSIfSelectable, four arguments). EA skips the partner when the visit has none. So
        // the partner is set aside at the undressing, after he got his own moodlet, and is back at the message; nothing waits in between. Should an
        // error come between the two, EA's visit ends with it, and the partner is given back at the next undressing or message of anybody.

        static bool SckAlone<T>(RabbitHole.VisitRabbitHoleBase<T> v, Sim undressed) where T : InteractionInstance, new()
        {
            return v.Caught && v.IsGettingItOn && v.WooHooer == undressed && v.WooHooee != null && !(v.WooHooee.CurrentInteraction is RabbitHole.VisitRabbitHoleBase<T>);
        }

        static void SckAside<T>(RabbitHole.VisitRabbitHoleBase<T> v, Sim undressed, bool on) where T : InteractionInstance, new()
        {
            if (!SckAlone<T>(v, undressed)) return;
            if (!on || !sSckNoteOn) { PatchCounters()[kSckCaught]++; return; }
            Sim partner = v.WooHooee;
            RabbitHole.VisitRabbitHoleBase<T>.BaseDefinition d = v.InteractionDefinition as RabbitHole.VisitRabbitHoleBase<T>.BaseDefinition;
            if (d != null && partner.BuffManager != null) partner.BuffManager.AddElement(BuffNames.Embarrassed, d.VisitBuffOrigin);
            sSckVisit = v;
            sSckPartner = partner;
            v.WooHooee = null;
        }

        static void SckBack()
        {
            RabbitHole.VisitRabbitHole v = sSckVisit as RabbitHole.VisitRabbitHole;
            EiffelTower.TakeElevatorToTop e = sSckVisit as EiffelTower.TakeElevatorToTop;
            if (v != null && v.WooHooee == null) v.WooHooee = sSckPartner;
            if (e != null && e.WooHooee == null) e.WooHooee = sSckPartner;
            sSckVisit = null;
            sSckPartner = null;
        }

        public class SckCaughtHook
        {
            public void DressHook(OutfitCategories category)
            {
                if (sSckVisit != null) SckBack();  // an error came before the message
                DressOrig(category);
                if (category != OutfitCategories.Naked) return;
                try
                {
                    Sim s = (Sim)(object)this;
                    InteractionInstance now = s.CurrentInteraction;
                    RabbitHole.VisitRabbitHole v = now as RabbitHole.VisitRabbitHole;
                    EiffelTower.TakeElevatorToTop e = now as EiffelTower.TakeElevatorToTop;
                    if (v == null && e == null) return;
                    bool on = ShortcutOn("caughtworker");
                    if (v != null) SckAside<RabbitHole.VisitRabbitHole>(v, s, on);
                    else if (e != null) SckAside<EiffelTower.TakeElevatorToTop>(e, s, on);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSckCaught + 2]++; }
            }
            public void DressOrig(OutfitCategories category) { } // Sim.SwitchToOutfitWithoutSpin(OutfitCategories)

            public StyledNotification NoteHook(string message, StyledNotification.NotificationStyle style, ObjectGuid one, ObjectGuid two)
            {
                if (sSckVisit != null)
                {
                    try
                    {
                        if (sSckVisit.InstanceActor == (object)this) PatchCounters()[kSckCaught + 1]++;
                        SckBack();
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kSckCaught + 2]++; }
                }
                return NoteOrig(message, style, one, two);
            }
            public StyledNotification NoteOrig(string message, StyledNotification.NotificationStyle style, ObjectGuid one, ObjectGuid two) { return null; } // Sim.ShowTNSIfSelectable(string, style, ObjectGuid, ObjectGuid)
        }
    }
}
