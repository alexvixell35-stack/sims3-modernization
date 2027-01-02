using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Beds;
using Sims3.Gameplay.Objects.Electronics;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Guests at the second home, and four small ones (docs/12746). All ON by default (EA bugs), for all Sims. No tuning change. tripgraduate writes values EA saves anyway.
    //   guestsecondhome: a home the family owns besides the one it lives in has no Household, and a visit (VisitSituation) needs one. So a guest is never greeted there,
    //     and the front door stays shut for Sims who are not greeted. Here the guest who was phoned over, or who belongs to a family Sim's group, is greeted by EA's own
    //     GreetSimOnLot. EA's tests for "stay over" and "ask everyone to leave" and its stay-over step ask for the first home; they are asked again with the second home in
    //     its place for the length of that call (nothing in them waits). No visit is made there: its code reads the household of the lot. So the two orders, which only a
    //     visit offers, are put into the menu here; and the leave to stay over, which only a visit keeps, is read from the time EA notes in the relationship of host and guest.
    //     It ends at EA's hour in the morning. With it the guest may sleep there, is not sent home by the game for having nothing to do or by the curfew, nor when he leaves a group.
    //   doctorinside: Medical.OnTriggerEmergency wants to leave out a doctor who is inside a building, but tests RabbitHoleInteraction<Sim, RabbitHole>, which none of
    //     the orders written for one building is. Here such a doctor finds no patient, and is not listed as one who could have helped. The alarm's own method is left alone: a save keeps its name.
    //   alienrepair: RepairableComponent.OnRepaired sends the alien's event in place of the one for a repair. Here the second one follows.
    //   tripgraduate: SimDescription.MergeTravelInformation takes the age from the trip but not the days in that age, and graduation waits for exactly day 1. Here they begin anew.
    //   frightbladder: BuffTerrified and the haunted house queue an accident without asking for the need. Mummies and PlantSims have it switched off.
    public static partial class Fixes
    {
        const int kGdrGuest = 124630, kGdrDoctor = 124640, kGdrAlien = 124650, kGdrGrad = 124660, kGdrFright = 124670;  // each: would (off) / done (on) / errors
        static readonly Type sGdrCall = typeof(Phone).GetNestedType("CallInviteOver", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sGdrAlien = typeof(RepairableComponent).GetNestedType("AlienRepair", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly Type sGdrAccident = typeof(Sim.BladderFailure).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sGdrHome = typeof(Household).GetField("mLotHome", kInstAll), sGdrOff = typeof(Motive).GetField("mInstanceDisabled", kInstAll),
            sGdrTalker = typeof(SocialComponent).GetField("mSim", kInstAll), sGdrMorning = typeof(VisitSituation).GetField("kStayOverClearTime", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

        static bool GdrHave(object found, string what)
        {
            if (found == null) AppliedLog().Add("not found: " + what);
            return found != null;
        }

        static void ApplyGuestDoor()
        {
            Type[] social = new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) };
            Type[] test = new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
            if (GdrHave(sGdrCall, "guestsecondhome: Phone.CallInviteOver"))
                Patch(sGdrCall, "GoToLotSuccess", new Type[] { typeof(Sim), typeof(float) }, typeof(GdrPhoneHook), "ThereHook", "ThereOrig");
            Patch(typeof(Sim), "LotChanged", new Type[] { typeof(Lot), typeof(int), typeof(int) }, typeof(GdrLotHook), "LotHook", "LotOrig");
            Patch(typeof(GroupingSituation), "AddParticpant", new Type[] { typeof(Sim) }, typeof(GdrGroupHook), "AddHook", "AddOrig");
            Patch(typeof(SocialCallback), "Goodbye", social, typeof(GdrByeHook), "ByeHook", "ByeOrig");
            Patch(typeof(SocialCallback), "EveryoneGoHome", social, typeof(GdrByeHook), "AllHook", "AllOrig");
            Patch(typeof(SocialComponent), "GetUnfilteredSocials", new Type[] { typeof(Sim), typeof(Sim), typeof(Relationship) }, typeof(GdrMenuHook), "TalkHook", "TalkOrig");
            if (GdrHave(sGdrTalker, "guestsecondhome: SocialComponent.mSim"))
                Patch(typeof(SocialComponent), "GetAllInteractionsForSim", new Type[] { typeof(Sim), typeof(bool) }, typeof(GdrMenuHook), "MenuHook", "MenuOrig");
            if (GdrHave(sGdrMorning, "guestsecondhome: VisitSituation.kStayOverClearTime"))
            {
                Patch(typeof(BedSleep), "CanSleep", new Type[] { typeof(Sim), typeof(GreyedOutTooltipCallback).MakeByRefType(), typeof(bool), typeof(GameObject) }, typeof(GdrBedHook), "SleepHook", "SleepOrig");
                Patch(typeof(Sim), "get_IsSimInSituationWhichRulesOutMetaAutonomy", Type.EmptyTypes, typeof(GdrNightHook), "BusyHook", "BusyOrig");
                Patch(typeof(Sim), "IsSupervised", Type.EmptyTypes, typeof(GdrNightHook), "CareHook", "CareOrig");
                Patch(typeof(Sim), "EnforceChildCurfew", Type.EmptyTypes, typeof(GdrNightHook), "ChildHook", "ChildOrig");
                Patch(typeof(GroupingSituation), "RemoveFromParticipantList", new Type[] { typeof(Sim), typeof(GroupingSituation.LeavingReasons) }, typeof(GdrOutHook), "OutHook", "OutOrig");
            }
            if (GdrHave(sGdrHome, "guestsecondhome: Household.mLotHome"))
            {
                Patch(typeof(SocialTest), "TestAskNPCToStayOver", test, typeof(GdrAskHook), "StayHook", "StayOrig");
                Patch(typeof(SocialTest), "TestAskEveryoneToLeave", test, typeof(GdrAskHook), "LeaveHook", "LeaveOrig");
                Patch(typeof(SocialCallback), "OnStayOver", new Type[] { typeof(Sim), typeof(Sim), typeof(bool) }, typeof(GdrStayHook), "StayHook", "StayOrig");
            }
            Patch(typeof(Medical), "VictimTest", new Type[] { typeof(Sim) }, typeof(GdrVictimHook), "VictimHook", "VictimOrig");
            Patch(typeof(MedicalEmergencySituation), "DoctorTest", new Type[] { typeof(Sim) }, typeof(GdrDoctorHook), "DoctorHook", "DoctorOrig");
            if (GdrHave(sGdrAlien, "alienrepair: RepairableComponent.AlienRepair"))
                Patch(typeof(RepairableComponent), "OnRepaired", new Type[] { typeof(IActor) }, typeof(GdrRepairHook), "DoneHook", "DoneOrig");
            Patch(typeof(SimDescription), "MergeTravelInformation", new Type[] { typeof(SimDescription) }, typeof(GdrHomeHook), "MergeHook", "MergeOrig");
            if (GdrHave(sGdrAccident, "frightbladder: Sim.BladderFailure.Definition") && GdrHave(sGdrOff, "frightbladder: Motive.mInstanceDisabled"))
                Patch(sGdrAccident, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(GdrFrightHook), "TestHook", "TestOrig");
        }

        // ---- guestsecondhome ---------------------------------------------------------------------------------------------

        // A home this played Sim's family owns besides the one it lives in, and where nobody else lives.
        static bool GdrSecond(Lot lot, Sim host)
        {
            if (lot == null || lot.IsWorldLot || lot.Household != null || !lot.IsResidentialLot || host == null || !host.IsSelectable) return false;
            Household family = host.Household;
            return family.LotHome != null && lot != family.LotHome && family.RealEstateManager != null && family.RealEstateManager.FindProperty(lot) != null;
        }

        // Both there, one of the family and one who is not?
        static bool GdrPair(Sim host, Sim guest)
        {
            return host != null && guest != null && guest.LotCurrent == host.LotCurrent && guest.Household != null && guest.Household != host.Household && GdrSecond(host.LotCurrent, host);
        }

        static void GdrGreet(Sim host, Sim guest)
        {
            int[] c = PatchCounters();
            try
            {
                if (!GdrPair(host, guest) || guest.IsGreetedOnLot(host.LotCurrent)) return;
                if (!ShortcutOn("guestsecondhome")) { c[kGdrGuest]++; return; }
                guest.GreetSimOnLot(host.LotCurrent);
                c[kGdrGuest + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGdrGuest + 2]++; }
        }

        // A guest sets foot on a lot, or joins a group there. His leader may still be on the way.
        static void GdrArrive(Sim guest, GroupingSituation group)
        {
            try
            {
                if (guest == null || guest.HasBeenDestroyed || guest.Household == null) return;
                Lot lot = guest.LotCurrent;
                if (lot == null || lot.IsWorldLot || lot.Household != null || !lot.IsResidentialLot || guest.IsSelectable) return;
                if (group == null && guest.Autonomy != null && guest.Autonomy.SituationComponent != null) group = guest.GetSituationOfType<GroupingSituation>();
                Sim leader = group == null ? null : group.Leader;
                if (leader == null || !GdrSecond(lot, leader) || guest.IsGreetedOnLot(lot)) return;
                int[] c = PatchCounters();
                if (!ShortcutOn("guestsecondhome")) { c[kGdrGuest]++; return; }
                guest.GreetSimOnLot(lot);
                c[kGdrGuest + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGdrGuest + 2]++; }
        }

        public class GdrPhoneHook
        {
            public void ThereHook(Sim sim, float f)
            {
                GdrGreet(((InteractionInstance)(object)this).InstanceActor, sim);  // before EA looks for his first social: the way to the host leads through the door
                ThereOrig(sim, f);
            }
            public void ThereOrig(Sim sim, float f) { } // receives Phone.CallInviteOver.GoToLotSuccess
        }

        public class GdrLotHook
        {
            public void LotHook(Lot previousLot, int previousLevel, int previousRoomId)
            {
                LotOrig(previousLot, previousLevel, previousRoomId);
                if (!GameStates.IsGameShuttingDown) GdrArrive((Sim)(object)this, null);
            }
            public void LotOrig(Lot previousLot, int previousLevel, int previousRoomId) { } // receives Sim.LotChanged
        }

        public class GdrGroupHook
        {
            public void AddHook(Sim participant)
            {
                AddOrig(participant);
                GdrArrive(participant, (GroupingSituation)(object)this);
            }
            public void AddOrig(Sim participant) { } // receives GroupingSituation.AddParticpant
        }

        // Is this a question about guests at the second home, which EA's code asks of the first one?
        static bool GdrAsk(Sim actor, Sim target)
        {
            try { return GdrPair(actor, target) && ShortcutOn("guestsecondhome"); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGdrGuest + 2]++; return false; }
        }

        public class GdrAskHook
        {
            public static bool StayHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ok = StayOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback);
                if (ok || isAutonomous || !GdrAsk(actor, target)) return ok;
                Household family = actor.Household;
                Lot first = family.LotHome;
                sGdrHome.SetValue(family, actor.LotCurrent);
                try { return StayOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback); }
                finally { sGdrHome.SetValue(family, first); }
            }
            public static bool StayOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SocialTest.TestAskNPCToStayOver

            public static bool LeaveHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                bool ok = LeaveOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback);
                if (ok || !GdrAsk(actor, target)) return ok;
                Household family = actor.Household;
                Lot first = family.LotHome;
                sGdrHome.SetValue(family, actor.LotCurrent);
                try { return LeaveOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback); }
                finally { sGdrHome.SetValue(family, first); }
            }
            public static bool LeaveOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives SocialTest.TestAskEveryoneToLeave
        }

        // EA ends the date of the two when the guest stays; its own code does so for a visit only.
        static void GdrEndDate(Sim host, Sim guest)
        {
            GroupingSituation g = guest.GetSituationOfType<GroupingSituation>();
            if (g != null && g.RomanticGrouping && g.AreBothSimsInDate(guest, host)) GroupingSituation.RemoveSimFromGroupSituation(guest, GroupingSituation.LeavingReasons.AskToStayOver);
        }

        // The orders only a visit offers. Each goes through EA's own tests, as all the others in the menu.
        static void GdrOfferStay(SocialComponent part, Sim actor, Sim target, List<InteractionObjectPair> list)
        {
            try
            {
                if (list == null || target == null || target.Service != null || !GdrAsk(actor, target)) return;
                GdrOffer(part, actor, target, list, CommodityTypes.Friendly, "Ask NPC To Stay Over");
                if (actor.CanGetRomantic(target, false)) GdrOffer(part, actor, target, list, CommodityTypes.Amorous, "Ask NPC To Stay Over Romantically");
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGdrGuest + 2]++; }
        }

        static void GdrOffer(SocialComponent part, Sim actor, Sim target, List<InteractionObjectPair> list, CommodityTypes tone, string order)
        {
            List<SocialInteractionCandidate> one = new List<SocialInteractionCandidate>();
            one.Add(new SocialInteractionCandidate(order, new string[0], null));
            part.AddSocials(actor, target, one, false, int.MaxValue, list, new string[] { CommodityData.Get(tone).GetChangeToneText() }, TraitNames.Unknown);
        }

        static IEnumerable<InteractionObjectPair> GdrOfferLeave(SocialComponent part, Sim actor, IEnumerable<InteractionObjectPair> offered)
        {
            try
            {
                Sim guest = (Sim)sGdrTalker.GetValue(part);
                if (offered == null || guest == null || guest.Service != null || !GdrAsk(actor, guest)) return offered;
                List<InteractionObjectPair> all = new List<InteractionObjectPair>(offered);
                all.Add(new InteractionObjectPair(new NotAutonomousForSelectableSims("Ask Everyone to Leave", new string[0], null, false), guest));
                return all;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGdrGuest + 2]++; return offered; }
        }

        public class GdrMenuHook
        {
            public List<InteractionObjectPair> TalkHook(Sim actor, Sim target, Relationship r)
            {
                List<InteractionObjectPair> list = TalkOrig(actor, target, r);
                GdrOfferStay((SocialComponent)(object)this, actor, target, list);
                return list;
            }
            public List<InteractionObjectPair> TalkOrig(Sim actor, Sim target, Relationship r) { return null; } // receives SocialComponent.GetUnfilteredSocials

            public IEnumerable<InteractionObjectPair> MenuHook(Sim actor, bool isAutonomous)
            {
                IEnumerable<InteractionObjectPair> all = MenuOrig(actor, isAutonomous);
                return isAutonomous ? all : GdrOfferLeave((SocialComponent)(object)this, actor, all);
            }
            public IEnumerable<InteractionObjectPair> MenuOrig(Sim actor, bool isAutonomous) { return null; } // receives SocialComponent.GetAllInteractionsForSim
        }

        // May this guest stay the night at the played family's second home, where he is? EA notes when a guest was asked; the leave ends at the next morning hour.
        static bool GdrStays(Sim guest)
        {
            try
            {
                if (guest == null || guest.HasBeenDestroyed || guest.Household == null) return false;
                Lot lot = guest.LotCurrent;
                Household family = Household.ActiveHousehold;
                if (lot == null || lot.IsWorldLot || lot.Household != null || !lot.IsResidentialLot || family == null || guest.Household == family || lot == family.LotHome) return false;
                if (family.RealEstateManager == null || family.RealEstateManager.FindProperty(lot) == null || !guest.IsGreetedOnLot(lot)) return false;
                float morning = Convert.ToSingle(sGdrMorning.GetValue(null));
                foreach (Sim host in family.Sims)
                {
                    Relationship r = Relationship.Get(guest, host, false);
                    if (r == null) continue;
                    DateAndTime asked = r.SimDescriptionA == guest.SimDescription ? r.mWhenAllowedToStayOverSimA : r.mWhenAllowedToStayOverSimB;
                    if (asked.Ticks != 0 && SimClock.ElapsedTime(TimeUnit.Hours, asked) < SimClock.HoursUntil(asked, morning)) return ShortcutOn("guestsecondhome");
                }
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGdrGuest + 2]++; return false; }
        }

        public class GdrBedHook
        {
            public static bool SleepHook(Sim a, ref GreyedOutTooltipCallback greyedOutTooltipCallback, bool isAutonomous, GameObject target)
            {
                if (SleepOrig(a, ref greyedOutTooltipCallback, isAutonomous, target)) return true;
                if (!isAutonomous || (target != null && target.LotCurrent != a.LotCurrent) || !GdrStays(a)) return false;
                // The rest of EA's rule: tired, or it is his bedtime; and nothing keeps him awake, which the answer for an order of the player's tells.
                if (!a.Motives.IsSleepy() && !a.Autonomy.ConsiderSleepingEvenWhenNotSleepy()) return false;
                GreyedOutTooltipCallback tip = null;
                return SleepOrig(a, ref tip, false, target);
            }
            public static bool SleepOrig(Sim a, ref GreyedOutTooltipCallback greyedOutTooltipCallback, bool isAutonomous, GameObject target) { return false; } // receives BedSleep.CanSleep
        }

        public class GdrNightHook
        {
            public bool BusyHook() { return BusyOrig() || GdrStays((Sim)(object)this); }
            public bool BusyOrig() { return false; } // receives Sim.get_IsSimInSituationWhichRulesOutMetaAutonomy

            public bool CareHook() { return CareOrig() || GdrStays((Sim)(object)this); }
            public bool CareOrig() { return false; } // receives Sim.IsSupervised

            public void ChildHook() { if (!GdrStays((Sim)(object)this)) ChildOrig(); }
            public void ChildOrig() { } // receives Sim.EnforceChildCurfew
        }

        // The reasons for which EA sends a guest home from a group, unless he stays over.
        static bool GdrSentHome(GroupingSituation.LeavingReasons why)
        {
            return why == GroupingSituation.LeavingReasons.Mood || why == GroupingSituation.LeavingReasons.Work || why == GroupingSituation.LeavingReasons.MemberConflict
                || why == GroupingSituation.LeavingReasons.TooRomantic || why == GroupingSituation.LeavingReasons.TooManyPeople;
        }

        public class GdrOutHook
        {
            public bool OutHook(Sim participant, GroupingSituation.LeavingReasons reason)
            {
                bool tired = reason == GroupingSituation.LeavingReasons.Energy, stays = (tired || GdrSentHome(reason)) && GdrStays(participant);
                if (stays && tired) return false;  // EA does not ask how tired a guest is who stays over
                bool gone = OutOrig(participant, reason);
                if (stays) Sim.RemoveGoHomeInteractions(participant, true);
                return gone;
            }
            public bool OutOrig(Sim participant, GroupingSituation.LeavingReasons reason) { return false; } // receives GroupingSituation.RemoveFromParticipantList
        }

        public class GdrStayHook
        {
            // EA greets the guest on the first home and sends him there.
            public static void StayHook(Sim actor, Sim target, bool showTNS)
            {
                if (!GdrAsk(actor, target)) { StayOrig(actor, target, showTNS); return; }
                Household family = actor.Household;
                Lot first = family.LotHome;
                sGdrHome.SetValue(family, actor.LotCurrent);
                try { StayOrig(actor, target, showTNS); }
                finally { sGdrHome.SetValue(family, first); }
                GdrEndDate(actor, target);
                PatchCounters()[kGdrGuest + 1]++;
            }
            public static void StayOrig(Sim actor, Sim target, bool showTNS) { } // receives SocialCallback.OnStayOver
        }

        // The goodbye between host and guest, either way round. Only a guest who was let in goes home; a passer-by steps aside as before.
        static bool GdrBye(Sim actor, Sim target)
        {
            int[] c = PatchCounters();
            try
            {
                Sim host = null, guest = null;
                if (GdrPair(actor, target)) { host = actor; guest = target; }
                else if (GdrPair(target, actor)) { host = target; guest = actor; }
                if (guest == null || guest.Service != null || !guest.IsGreetedOnLot(host.LotCurrent) || VisitSituation.IsVisiting(guest)) return false;
                if (!ShortcutOn("guestsecondhome")) { c[kGdrGuest]++; return false; }
                if (!Sim.MakeSimGoHome(guest, false, new InteractionPriority(InteractionPriorityLevel.High))) return false;
                GroupingSituation.RemoveSimFromGroupSituation(guest, GroupingSituation.LeavingReasons.AskToLeave);
                c[kGdrGuest + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGdrGuest + 2]++; return false; }
        }

        // Everyone at the second home who is not of the family, by EA's own test and its own step for one guest.
        static void GdrAllHome(Sim actor, string interaction, ActiveTopic topic, InteractionInstance i)
        {
            try
            {
                foreach (Sim s in new List<Sim>(actor.LotCurrent.GetSims()))
                    if (s != null && !s.HasBeenDestroyed && GdrPair(actor, s) && SocialCallback.IsSimValidForLeaving(s)) SocialCallback.TargetAskedToLeave(actor, s, interaction, topic, i);
                PatchCounters()[kGdrGuest + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kGdrGuest + 2]++; }
        }

        public class GdrByeHook
        {
            public static void ByeHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                if (!GdrBye(actor, target)) ByeOrig(actor, target, interaction, topic, i);
            }
            public static void ByeOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.Goodbye

            public static void AllHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                if (GdrAsk(actor, target)) GdrAllHome(actor, interaction, topic, i);
                else AllOrig(actor, target, interaction, topic, i);
            }
            public static void AllOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.EveryoneGoHome
        }

        // ---- doctorinside ------------------------------------------------------------------------------------------------

        // True: this doctor is inside a building and is left out.
        static bool GdrInside(Sim doctor)
        {
            int[] c = PatchCounters();
            try
            {
                if (doctor == null || !(doctor.Posture is InRabbitHolePosture)) return false;
                if (!ShortcutOn("doctorinside")) { c[kGdrDoctor]++; return false; }
                c[kGdrDoctor + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGdrDoctor + 2]++; return false; }
        }

        public class GdrVictimHook
        {
            public bool VictimHook(Sim s)
            {
                if (!VictimOrig(s)) return false;
                SimDescription doctor = ((Medical)(object)this).OwnerDescription;
                return doctor == null || !GdrInside(doctor.CreatedSim);
            }
            public bool VictimOrig(Sim s) { return false; } // receives Medical.VictimTest
        }

        public class GdrDoctorHook
        {
            public bool DoctorHook(Sim s) { return DoctorOrig(s) && !GdrInside(s); }
            public bool DoctorOrig(Sim s) { return false; } // receives MedicalEmergencySituation.DoctorTest
        }

        // ---- alienrepair -------------------------------------------------------------------------------------------------

        static bool GdrByAlien(IActor actor)
        {
            InteractionInstance now = actor == null ? null : actor.CurrentInteraction as InteractionInstance;
            return now != null && now.GetType() == sGdrAlien;
        }

        static void GdrRepaired(RepairableComponent part, IActor actor)
        {
            int[] c = PatchCounters();
            try
            {
                if (!ShortcutOn("alienrepair")) { c[kGdrAlien]++; return; }
                EventTracker.SendEvent(EventTypeId.kRepairedObject, actor, part.Owner);
                c[kGdrAlien + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGdrAlien + 2]++; }
        }

        public class GdrRepairHook
        {
            public void DoneHook(IActor actor)
            {
                bool alien = GdrByAlien(actor);
                DoneOrig(actor);
                if (alien) GdrRepaired((RepairableComponent)(object)this, actor);
            }
            public void DoneOrig(IActor actor) { } // receives RepairableComponent.OnRepaired
        }

        // ---- tripgraduate ------------------------------------------------------------------------------------------------

        // wasTeen and had: age and graduation of the Sim at home before the trip was merged in.
        static void GdrGrownUp(SimDescription d, SimDescription trip, bool wasTeen, GraduationType had)
        {
            int[] c = PatchCounters();
            try
            {
                if (!wasTeen || had != GraduationType.None || !d.IsHuman || !d.YoungAdult) return;
                if (trip != null && (trip.GraduationType == GraduationType.Graduate || trip.GraduationType == GraduationType.Valedictorian)) return;
                if (d.GraduationType != GraduationType.None && d.GraduationType != GraduationType.NoSchool) return;
                if (!ShortcutOn("tripgraduate")) { c[kGdrGrad]++; return; }
                // A merge of another mod brings "no school" along from a world without one. Whether the home town has a school, EA's next midnight looks up itself.
                d.GraduationType = GraduationType.None;
                d.UserDaysInCurrentAge = 0;  // as a birthday at home
                CareerManager jobs = d.CareerManager;
                if (jobs != null && jobs.School != null && jobs.GraduatedSchool == null) jobs.GraduatedSchool = jobs.School;  // its name and the grade, as EA keeps them when a Sim grows up at home
                c[kGdrGrad + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kGdrGrad + 2]++; }
        }

        public class GdrHomeHook
        {
            public void MergeHook(SimDescription importedDescription)
            {
                SimDescription d = (SimDescription)(object)this;
                bool teen = d.Teen;
                GraduationType had = d.GraduationType;
                MergeOrig(importedDescription);
                GdrGrownUp(d, importedDescription, teen, had);
            }
            public void MergeOrig(SimDescription importedDescription) { } // receives SimDescription.MergeTravelInformation(SimDescription)
        }

        // ---- frightbladder -----------------------------------------------------------------------------------------------

        static bool GdrNoBladder(Sim s)
        {
            if (s == null || s.Motives == null) return false;
            Motive m = s.Motives.GetMotive(CommodityKind.Bladder);
            return m == null || (bool)sGdrOff.GetValue(m);
        }

        public class GdrFrightHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback callback)
            {
                bool ok = TestOrig(a, target, isAutonomous, ref callback);
                if (!ok || isAutonomous) return ok;
                int[] c = PatchCounters();
                try
                {
                    if (!GdrNoBladder(a)) return true;
                    if (!ShortcutOn("frightbladder")) { c[kGdrFright]++; return true; }
                    c[kGdrFright + 1]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kGdrFright + 2]++; return true; }
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback callback) { return false; } // receives Sim.BladderFailure.Definition.Test
        }
    }
}
