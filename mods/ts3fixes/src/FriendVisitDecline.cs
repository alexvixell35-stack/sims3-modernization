using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // friendvisitdecline (tuning kFriendVisitDecline, ON by default, restores EA intent; docs/2620).
    //
    // [verified, decompiled School.FriendsAfterSchool] At the school-bus pickup (PickUpYoungsters, active-household children
    // only) the visit branch picks a classmate and calls createdSim.GreetSimOnLot(friend.LotHome) BEFORE it asks the player
    // ("VisitFriendsHouse" AcceptCancelDialog). When the player says No, EA returns and the greeting stays: GreetSimOnLot ->
    // Household.AddGreetedLotToHousehold adds the lot to the household-wide, saved mGreetedLots, and IsGreetedOnLot reads that
    // list for a normal household. EA clears it only when the household's last member leaves that lot (Sim.cs ungreet path) or
    // on a move; the child never went there. So the whole household counts as greeted at the friend's home after a refused
    // visit: no doorbell, walk-in, and the camera sees inside (Camera uses GreetedLots).
    // Fix: after EA's method, when no visit was set (SimToVisit == null), every lot that the call added to the household's
    // greeted lots and that is a classmate's home is taken back with EA's own Sim.RemoveSimGreetedOnLot, unless a member of the
    // household stands on that lot. An accepted visit keeps EA's greeting. Nothing else changes; a player order is not touched
    // (the dialog answer is the player's order and is followed as EA follows it).
    //
    // Counters: [13800] greeting taken back, [13801] kept (a household member is on that lot), [13802] errors, [14440] would
    // (switch off: a refused visit left the classmate's lot greeted; read-only, EA's state kept).
    public static partial class Fixes
    {
        const int kFvdUngreeted = 13800, kFvdKept = 13801, kFvdErrors = 13802, kFvdWould = 14440;

        static void ApplyFriendVisitDecline()
        {
            if (!ShortcutOn("friendvisitdecline")) return;
            Patch(typeof(School), "FriendsAfterSchool", Type.EmptyTypes, typeof(FvdHook), "AfterSchoolHook", "AfterSchoolOrig");
        }

        // Pure (also used by the check): take back a lot greeted during the call?
        //   visitSet: EA set SimToVisit (the player said yes); greetedBefore: the lot was greeted before the call;
        //   classmateHome: the lot is a classmate's home (the only lot EA's visit branch greets); memberOnLot: a household member
        //   stands on it (EA's own ungreet keeps the lot then).
        internal static bool FvdUngreet(bool visitSet, bool greetedBefore, bool classmateHome, bool memberOnLot)
        {
            return !visitSet && !greetedBefore && classmateHome && !memberOnLot;
        }

        static bool FvdClassmateHome(School school, Lot lot)
        {
            List<SimDescription> mates = school.Coworkers;
            if (mates == null) return false;
            foreach (SimDescription sd in mates)
                if (sd != null && sd.LotHome == lot) return true;
            return false;
        }

        static bool FvdMemberOn(Household hh, Lot lot)
        {
            foreach (Sim s in hh.AllActors)
                if (s != null && s.LotCurrent == lot) return true;
            return false;
        }

        static void FvdAfter(School school, Sim kid, Household hh, List<Lot> before)
        {
            if (school.SimToVisit != null) return;  // accepted (or the bring-home branch): EA's state stands
            int[] c = PatchCounters();
            foreach (Lot lot in new List<Lot>(hh.GreetedLots))
            {
                if (lot == null || before.Contains(lot) || !FvdClassmateHome(school, lot)) continue;
                bool on = FvdMemberOn(hh, lot);
                if (!FvdUngreet(false, false, true, on)) { c[kFvdKept]++; continue; }
                if (!ShortcutOn("friendvisitdecline")) { c[kFvdWould]++; continue; }
                kid.RemoveSimGreetedOnLot(lot);  // EA's Household.RemoveGreetedLotForHousehold(lot, kid), the pair of GreetSimOnLot
                kid.RecalculateAllowedRooms();   // as GreetSimOnLot did after the greeting
                c[kFvdUngreeted]++;
            }
        }

        public class FvdHook
        {
            public void AfterSchoolHook()
            {
                School school = (School)(object)this;
                Sim kid = null;
                Household hh = null;
                List<Lot> before = null;
                try
                {
                    kid = school.OwnerDescription == null ? null : school.OwnerDescription.CreatedSim;
                    hh = kid == null ? null : kid.Household;
                    // the snapshot is taken off too (one short list copy per child at the bus), so the off arm counts the case
                    if (hh != null) before = new List<Lot>(hh.GreetedLots);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFvdErrors]++; before = null; }
                AfterSchoolOrig();
                if (before == null) return;
                try { FvdAfter(school, kid, hh, before); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFvdErrors]++; }
            }
            public void AfterSchoolOrig() { } // receives School.FriendsAfterSchool's original body
        }

        // FriendVisitDeclineCheck run|result (read-only; result also writes the counter line to the log). Rows: a refused
        // visit takes back the friend's lot; an accepted visit, a
        // lot greeted before, a lot that is no classmate's home or a member on the lot keep EA's state. live: the active
        // household's greeted lots that are the home of a school classmate of one of its children (candidates EA may have left).
        public static object FriendVisitDeclineCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "friendvisitdecline: ungreeted 13800=" + c[13800] + ", kept 13801=" + c[13801] + ", errors 13802=" + c[13802];
            if (what == "result")
            {
                string line = "friendvisitdecline result (switch " + (ShortcutOn("friendvisitdecline") ? "on" : "off") + "): would 14440=" + c[14440]
                    + ", fixed 13800=" + c[13800] + ", errors 13802=" + c[13802] + ", kept 13801=" + c[13801];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "friendvisitdecline <run|result>";
            bool on = ShortcutOn("friendvisitdecline");
            bool rows = FvdUngreet(false, false, true, false) && !FvdUngreet(true, false, true, false) && !FvdUngreet(false, true, true, false)
                && !FvdUngreet(false, false, false, false) && !FvdUngreet(false, false, true, true);
            int lots = 0, mates = 0;
            Household hh = Household.ActiveHousehold;
            if (hh != null)
            {
                foreach (Lot lot in hh.GreetedLots)
                {
                    if (lot == null) continue;
                    lots++;
                    foreach (Sim s in hh.Sims)
                        if (s != null && s.School != null && FvdClassmateHome(s.School, lot) && !FvdMemberOn(hh, lot)) { mates++; break; }
                }
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "friendvisitdecline check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + lots + " greeted lots, " + mates
                + " of them a classmate's home with nobody of the household there; hooks=" + EpSwapCount(typeof(FvdHook)) + "/1; verdict: " + verdict + "; " + counters;
        }
    }
}
