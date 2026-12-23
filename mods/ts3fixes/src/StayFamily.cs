using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // One guest of a family leaves, the other may stay the night; a rude guest and hosts who sleep (docs/12240).
    // Two switches, both ON by default. No tuning value changes. [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   stayfamily  [114920-114922] who may stay the night stays when the visit of a relative ends by time or distress
    //   rudeasleep  [114923-114925] a host who sleeps is not sent to a guest who misbehaves
    public static partial class Fixes
    {
        const int kStfStay = 114920, kStfSleep = 114923;
        const BindingFlags kStfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sStfLeaving = typeof(VisitSituation).GetNestedType("TimeForGuestToLeave", kStfAll);
        static readonly Type sStfRude = typeof(VisitSituation).GetNestedType("GuestBehavingInappropriately", kStfAll);
        static readonly FieldInfo sStfHosts = typeof(VisitSituation).GetField("mHosts", kStfAll);
        static readonly FieldInfo sStfText = sStfRude == null ? null : sStfRude.GetField("mTnsText", kStfAll);
        static readonly FieldInfo sStfSent = sStfRude == null ? null : sStfRude.GetField("mInteraction", kStfAll);

        // The lot a family is leaving right now, while EA's MakeGuestHouseholdExitToYard runs. Should that ever
        // yield, another caller for this lot only finds out who of the family stays.
        static Lot sStfNow;

        static void ApplyStayFamily()
        {
            if (ShortcutOn("stayfamily"))
            {
                if (sStfLeaving == null) AppliedLog().Add("stayfamily: members not found, not patched");
                else
                {
                    Patch(typeof(VisitSituation), "MakeGuestHouseholdExitToYard", typeof(StfFamilyHook), "FamilyHook", "FamilyOrig");
                    Patch(typeof(VisitSituation), "MakeSimExitToYard", new Type[] { typeof(Lot), typeof(Sim), typeof(bool) }, typeof(StfSimHook), "SimHook", "SimOrig");
                    Patch(sStfLeaving, "AllGuestsHouseholdMembersOutside", typeof(StfOutsideHook), "OutsideHook", "OutsideOrig");
                    Patch(typeof(Sim), "RemoveGreetedLotForSim", typeof(StfGreetHook), "GreetHook", "GreetOrig");
                }
            }
            if (ShortcutOn("rudeasleep"))
            {
                if (sStfRude == null || sStfHosts == null || sStfText == null || sStfSent == null) AppliedLog().Add("rudeasleep: members not found, not patched");
                else Patch(sStfRude, "Init", typeof(StfRudeHook), "RudeHook", "RudeOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Only an end by the hour or by distress leaves relatives out. After bad manners the whole family goes, as EA has it.
        internal static bool StfSplits(VisitSituation.GuestLeaveReason reason)
        {
            return reason == VisitSituation.GuestLeaveReason.TooLate || reason == VisitSituation.GuestLeaveReason.GuestInMotiveDistress;
        }

        // A baby or toddler stays only beside a teen or older of his family who stays, or in daycare. A pet stays with
        // such a relative too; nobody can ask it to stay.
        internal static bool StfMayStay(bool permission, bool toddlerOrBelow, bool pet, bool minded)
        {
            return pet ? permission || minded : permission && (!toddlerOrBelow || minded);
        }

        // ---- stayfamily --------------------------------------------------------------------------------------------------

        static VisitSituation StfVisit(Sim s, Lot lot)
        {
            if (s == null || s.HasBeenDestroyed || s.LotCurrent != lot) return null;
            VisitSituation v = VisitSituation.FindVisitSituationInvolvingGuest(s);
            return v != null && !v.SituationExited && v.Lot == lot ? v : null;
        }

        // His own visit is not ending: a guest with permission who was asked to leave, or was rude, does not stay.
        static bool StfHolds(VisitSituation v) { return v != null && v.AllowedToStayOver && (v.Child == null || v.Child.GetType() != sStfLeaving); }

        internal static bool StfStays(Sim s, Lot lot)
        {
            VisitSituation v = StfVisit(s, lot);
            if (v == null) return false;
            bool small = s.SimDescription.ToddlerOrBelow, pet = s.SimDescription.IsPet;
            if (!small && !pet) return StfHolds(v);
            return StfMayStay(small ? v.AllowedToStayOver : StfHolds(v), small, pet, StfMinded(s, lot));
        }

        // Household.Sims holds no pets.
        static bool StfMinded(Sim small, Lot lot)
        {
            if (DaycareSituation.GetDaycareSituationForChild(small) != null) return true;
            foreach (Sim s in small.Household.Sims)
                if (s != small && s.SimDescription.TeenOrAbove && StfHolds(StfVisit(s, lot))) return true;
            return false;
        }

        // Somebody of the family on this lot, other than one of them, stays.
        static bool StfAnyStays(Sim of, Lot lot, Sim without)
        {
            if (of == null || of.Household == null || lot == null) return false;
            foreach (Sim s in of.Household.AllActors)
                if (s != without && StfStays(s, lot)) return true;
            return false;
        }

        static bool StfGhost(Sim s) { return s.SimDescription.IsGhost && !s.SimDescription.IsPlayableGhost; }

        static bool StfCarried(Sim small)
        {
            if (!(small.Posture is BeingCarriedPosture)) return false;
            Sim by = small.Posture.Container as Sim;
            return by != null && by.Household == small.Household;
        }

        // A baby or toddler of the family who has to go as well and whom nobody of them carries. Nobody goes home
        // without him: as long as there is one, EA's method does it (a relative picks him up and carries him out).
        static bool StfLeftBehind(Household family, Lot lot)
        {
            foreach (Sim t in family.Sims)
                if (t.SimDescription.ToddlerOrBelow && t.LotCurrent == lot && !StfStays(t, lot) && !StfCarried(t)) return true;
            return false;
        }

        // A relative who goes although the greeting of the family has to last. EA keeps one greeting for the whole
        // family, so an NPC in the yard would walk in again: he goes home. A played Sim goes to the yard, as EA has it.
        // False: EA's method does it.
        static bool StfSendOut(Lot lot, Sim s)
        {
            if (s.LotCurrent != lot || s.LotHome == null || StfGhost(s) || s.SimDescription.ToddlerOrBelow || StfLeftBehind(s.Household, lot)) return false;
            if (!s.IsSelectable || lot.IsHouseboatLot())
            {
                // without the others in his car: EA's list of them would take the one who stays along
                if (!(s.CurrentInteraction is GoOutside)) Sim.MakeSimGoHome(s, false);
                return true;
            }
            if (s.Posture is CarryingChildPosture) return false;
            bool small = false;
            foreach (Sim t in s.Household.Sims)
                if (t.SimDescription.ToddlerOrBelow && t.LotCurrent == lot && !t.IsOutside) small = true;
            if (!small) return false;
            // EA's own order; EA's method would wait for the small child who stays
            if (!(s.CurrentInteraction is GoHome))
                s.InteractionQueue.AddAfterCheckingForDuplicates(GoOutside.Singleton.CreateInstance(lot, s, new InteractionPriority(InteractionPriorityLevel.High), false, false));
            return true;
        }

        // The visit of a relative on this lot is ending, and only by the hour or by distress.
        static bool StfEnding(Sim of, Lot lot)
        {
            bool any = false;
            foreach (Sim s in of.Household.AllActors)
            {
                VisitSituation v = StfVisit(s, lot);
                if (v == null || v.Child == null || v.Child.GetType() != sStfLeaving) continue;
                if (!StfSplits(v.Reason)) return false;
                any = true;
            }
            return any;
        }

        public class StfFamilyHook
        {
            public static void FamilyHook(Lot lot, Sim host, Sim guest, VisitSituation.GuestLeaveReason reason, bool showTNS)
            {
                bool split = false;
                try
                {
                    if (StfSplits(reason) && StfAnyStays(guest, lot, null))
                    {
                        split = ShortcutOn("stayfamily");
                        PatchCounters()[split ? kStfStay + 1 : kStfStay]++;
                    }
                }
                catch (Exception) { split = false; PatchCounters()[kStfStay + 2]++; }
                if (!split) { FamilyOrig(lot, host, guest, reason, showTNS); return; }
                sStfNow = lot;
                try { FamilyOrig(lot, host, guest, reason, showTNS); }
                finally { sStfNow = null; }
            }
            public static void FamilyOrig(Lot lot, Sim host, Sim guest, VisitSituation.GuestLeaveReason reason, bool showTNS) { } // receives VisitSituation.MakeGuestHouseholdExitToYard's original body
        }

        public class StfSimHook
        {
            public static bool SimHook(Lot lot, Sim sim, bool makeGoHomeWhenAllChildrenOut)
            {
                if (sStfNow == null || sStfNow != lot || makeGoHomeWhenAllChildrenOut) return SimOrig(lot, sim, makeGoHomeWhenAllChildrenOut);
                try
                {
                    if (StfStays(sim, lot)) return false;
                    if (StfSendOut(lot, sim)) return !sim.IsOutside;
                }
                catch (Exception) { PatchCounters()[kStfStay + 2]++; }
                return SimOrig(lot, sim, makeGoHomeWhenAllChildrenOut);
            }
            public static bool SimOrig(Lot lot, Sim sim, bool makeGoHomeWhenAllChildrenOut) { return false; } // receives VisitSituation.MakeSimExitToYard's original body
        }

        // "Is the family out": who stays does not count; an NPC who is sent home counts until he has left the lot.
        public class StfOutsideHook
        {
            public bool OutsideHook()
            {
                if (ShortcutOn("stayfamily"))
                {
                    try
                    {
                        object st = this;
                        VisitSituation v = ((ChildSituation<VisitSituation>)st).Parent;
                        Sim guest = v == null ? null : v.Guest;
                        if (guest != null && StfSplits(v.Reason) && StfAnyStays(guest, v.Lot, null))
                        {
                            bool yard = StfLeftBehind(guest.Household, v.Lot);
                            foreach (Sim s in guest.Household.Sims)
                                if (s.LotCurrent == v.Lot && !StfGhost(s) && !StfStays(s, v.Lot) && (!s.IsOutside || (!yard && !s.IsSelectable))) return false;
                            return true;
                        }
                    }
                    catch (Exception) { PatchCounters()[kStfStay + 2]++; }
                }
                return OutsideOrig();
            }
            public bool OutsideOrig() { return true; } // receives VisitSituation.TimeForGuestToLeave.AllGuestsHouseholdMembersOutside's original body
        }

        // The greeting is the family's: the relative who goes into the yard must not take it from one who stays and is
        // outside himself (in the pool, say).
        public class StfGreetHook
        {
            public void GreetHook(Lot oldLot, bool ungreetIfOutside)
            {
                if (!ungreetIfOutside && ShortcutOn("stayfamily"))
                {
                    try
                    {
                        object o = this;
                        Sim s = (Sim)o;
                        if (StfAnyStays(s, oldLot, s) && StfEnding(s, oldLot)) return;
                    }
                    catch (Exception) { PatchCounters()[kStfStay + 2]++; }
                }
                GreetOrig(oldLot, ungreetIfOutside);
            }
            public void GreetOrig(Lot oldLot, bool ungreetIfOutside) { } // receives Sim.RemoveGreetedLotForSim's original body
        }

        // ---- rudeasleep --------------------------------------------------------------------------------------------------

        // The hosts who are awake; null when nobody EA would send is asleep.
        static List<Sim> StfAwake(VisitSituation v, List<Sim> hosts)
        {
            List<Sim> awake = new List<Sim>();
            bool any = false;
            foreach (Sim s in hosts)
            {
                if (s != null && s.IsSleeping && s.LotCurrent == v.Lot) any = true;
                else awake.Add(s);
            }
            return any ? awake : null;
        }

        public class StfRudeHook
        {
            // EA's body reads the host list once, from the visit. It gets the list without the sleepers for that time.
            // A call with a text of its own (the customer of a job scolds) is left alone: the player has to see that text.
            public void RudeHook(VisitSituation parent)
            {
                List<Sim> hosts = null, awake = null;
                try
                {
                    hosts = parent == null || sStfText.GetValue(this) != null ? null : (List<Sim>)sStfHosts.GetValue(parent);
                    if (hosts != null) awake = StfAwake(parent, hosts);
                    if (awake != null)
                    {
                        bool on = ShortcutOn("rudeasleep");
                        PatchCounters()[on ? kStfSleep + 1 : kStfSleep]++;
                        if (on) sStfHosts.SetValue(parent, awake);
                        else awake = null;
                    }
                }
                catch (Exception) { awake = null; PatchCounters()[kStfSleep + 2]++; }
                if (awake == null) { RudeOrig(parent); return; }
                try { RudeOrig(parent); }
                finally { sStfHosts.SetValue(parent, hosts); }
                // Nobody was sent, so nobody will end this state: go on as after EA's "ask to behave".
                try { if (sStfSent.GetValue(this) == null) parent.SetStateSocializing(); }
                catch (Exception) { PatchCounters()[kStfSleep + 2]++; }
            }
            public void RudeOrig(VisitSituation parent) { } // receives VisitSituation.GuestBehavingInappropriately.Init's original body
        }
    }
}
