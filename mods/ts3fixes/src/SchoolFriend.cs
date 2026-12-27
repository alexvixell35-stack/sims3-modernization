using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Friends after school (docs/12545). Two switches, both ON by default. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    //
    //   friendbuswait    [120517-120519] no friend and no seat on the bus for a pupil in detention; a friend who comes along leaves his club for the bus
    //   friendvisitstale [120520-120522] the pair of an after-school visit counts only on the day it was made
    public static partial class Fixes
    {
        const int kSfBus = 120517, kSfStale = 120520;
        const BindingFlags kSfAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly FieldInfo sSfAsked = typeof(School).GetField("mCheckedForVisitingToday", kSfAll), sSfClub = typeof(GoToSchoolInRabbitHole).GetField("mParticipatedInAfterschoolActivity", kSfAll);
        static readonly Dictionary<ulong, int> sSfPaired = new Dictionary<ulong, int>();  // guest: the day his visit was arranged (this session; nothing new in the save)
        static readonly Dictionary<ulong, int> sSfCounted = new Dictionary<ulong, int>();  // the bus asks again and again: one "would" per pupil and day

        // After ApplyCarpoolRides: PickUpYoungsters is swapped there too, and this hook has to see the finished list.
        static void ApplySchoolFriend()
        {
            bool bus = ShortcutOn("friendbuswait"), stale = ShortcutOn("friendvisitstale");
            if (bus && (sSfAsked == null || sSfClub == null))
            {
                AppliedLog().Add("friendbuswait: not found: " + (sSfAsked == null ? "School.mCheckedForVisitingToday" : "GoToSchoolInRabbitHole.mParticipatedInAfterschoolActivity"));
                bus = false;
            }
            if (bus)
            {
                Patch(typeof(School), "PickUpYoungsters", new Type[] { typeof(Lot), typeof(Lot), typeof(bool), typeof(CASAgeGenderFlags) }, typeof(SfBusHook), "PickHook", "PickOrig");
                Patch(typeof(School), "SimsGoingToVisit", new Type[] { typeof(Lot), typeof(Lot), typeof(bool) }, typeof(SfBusHook), "VisitHook", "VisitOrig");
            }
            if (bus || stale) Patch(typeof(School), "FriendsAfterSchool", Type.EmptyTypes, typeof(SfPairHook), "PairHook", "PairOrig");
            if (stale) Patch(typeof(VisitSituation), "Create", new Type[] { typeof(Sim), typeof(Lot) }, typeof(SfVisitHook), "CreateHook", "CreateOrig");
            if (bus || stale) World.OnWorldQuitEventHandler += delegate { sSfPaired.Clear(); sSfCounted.Clear(); };
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Is the pair from an earlier day? pairedDay -1: arranged before the game was loaded; then it can only be of today when
        // today is a school day and the bell has rung (EA drops the pair when a school day starts).
        internal static bool SfStale(int pairedDay, int today, bool schoolDay, bool afterBell) { return pairedDay >= 0 ? pairedDay != today : !(schoolDay && afterBell); }

        // Does the bus fetch him out of the club? Only a pupil of another household with a visit arranged and no club of his own.
        internal static bool SfFetch(bool playedHousehold, bool paired, bool inClub, bool ownClub) { return !playedHousehold && paired && inClub && !ownClub; }

        // ---- friendbuswait -----------------------------------------------------------------------------------------------

        // A field trip comes before detention, as in EA's school day.
        static bool SfDetained(School c, Sim s) { return c != null && s != null && c.CurentDetentionStatus != School.DetentionStatus.NoDetention && FieldTripSituation.GetFieldTripSituation(s) == null; }

        static bool SfFirstToday(Sim s)
        {
            int day = SimClock.ElapsedCalendarDays(), was;
            ulong id = s.SimDescription.SimDescriptionId;
            if (sSfCounted.TryGetValue(id, out was) && was == day) return false;
            sSfCounted[id] = day;
            return true;
        }

        static void SfRiders(List<Sim> list)
        {
            if (list == null) return;
            bool on = ShortcutOn("friendbuswait");
            int[] c = PatchCounters();
            for (int n = list.Count - 1; n >= 0; n--)
            {
                Sim s = list[n];
                School school = s == null || s.HasBeenDestroyed ? null : s.School;
                if (school == null) continue;
                bool paired = school.SimToVisit != null || school.SimToBringOver != null;
                if (!paired && s.IsInActiveHousehold && SfDetained(school, s))
                {
                    if (on) { list.RemoveAt(n); if (SfFirstToday(s)) c[kSfBus + 1]++; }
                    else if (SfFirstToday(s)) c[kSfBus]++;
                    continue;
                }
                GoToSchoolInRabbitHole day = s.CurrentInteraction as GoToSchoolInRabbitHole;
                if (day == null || !SfFetch(s.IsInActiveHousehold, paired, (bool)sSfClub.GetValue(day), AfterschoolActivity.GetAfterschoolActivityForToday(s) != null) || s.HasExitReason(ExitReason.StageComplete)) continue;
                if (!on) { if (SfFirstToday(s)) c[kSfBus]++; continue; }
                s.AddExitReason(ExitReason.StageComplete);  // as EA's bus does for a field trip; he has the bus next in his queue
                c[s.HasExitReason(ExitReason.StageComplete) ? kSfBus + 1 : kSfBus + 2]++;
            }
        }

        public class SfBusHook
        {
            // The bus asks for its riders when it is sent, when it arrives and all the time it waits.
            public List<Sim> PickHook(Lot startLot, Lot destLot, bool bCheckCurrentLot, CASAgeGenderFlags age)
            {
                List<Sim> list = PickOrig(startLot, destLot, bCheckCurrentLot, age);
                try { SfRiders(list); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfBus + 2]++; }
                return list;
            }
            public List<Sim> PickOrig(Lot startLot, Lot destLot, bool bCheckCurrentLot, CASAgeGenderFlags age) { return null; }

            public List<Sim> VisitHook(Lot startLot, Lot destLot, bool bCheckCurrentLot)
            {
                List<Sim> list = VisitOrig(startLot, destLot, bCheckCurrentLot);
                try { SfRiders(list); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfBus + 2]++; }
                return list;
            }
            public List<Sim> VisitOrig(Lot startLot, Lot destLot, bool bCheckCurrentLot) { return null; }
        }

        // ---- both --------------------------------------------------------------------------------------------------------

        public class SfPairHook
        {
            public void PairHook()
            {
                School school = (School)(object)this;
                Sim kid = null;
                bool had = true;
                try
                {
                    kid = school.OwnerDescription == null ? null : school.OwnerDescription.CreatedSim;
                    had = school.SimToVisit != null || school.SimToBringOver != null;
                    if (!had && SfDetained(school, kid) && sSfAsked != null && !(bool)sSfAsked.GetValue(school) && !kid.BuffManager.HasElement(BuffNames.Grounded))
                    {
                        if (ShortcutOn("friendbuswait"))
                        {
                            sSfAsked.SetValue(school, true);  // EA's own "asked today", back to false when the next school day starts
                            PatchCounters()[kSfBus + 1]++;
                            return;
                        }
                        PatchCounters()[kSfBus]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfBus + 2]++; }
                PairOrig();
                try
                {
                    if (had || kid == null) return;
                    Sim guest = school.SimToVisit != null ? kid : school.SimToBringOver;
                    if (guest != null) sSfPaired[guest.SimDescription.SimDescriptionId] = SimClock.ElapsedCalendarDays();
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfStale + 2]++; }
            }
            public void PairOrig() { }
        }

        // ---- friendvisitstale --------------------------------------------------------------------------------------------

        static bool SfPairOld(Sim guest)
        {
            int day;
            if (!sSfPaired.TryGetValue(guest.SimDescription.SimDescriptionId, out day)) day = -1;
            School c = guest.School;
            float now = SimClock.HoursPassedOfDay, bell = c.FinishTime;
            DateAndTime t = SimClock.CurrentTime();
            t.Ticks += SimClock.ConvertToTicks(bell - 0.1f - now, TimeUnit.Hours);
            bool schoolDay = c.IsWorkHour(t) && (HolidayManager.Instance == null || !HolidayManager.Instance.IsThisDayAHoliday(t));
            return SfStale(day, SimClock.ElapsedCalendarDays(), schoolDay, now >= bell - 0.5f);  // the bus is sent a little before the bell
        }

        public class SfVisitHook
        {
            public static VisitSituation CreateHook(Sim guest, Lot lot)
            {
                try
                {
                    School c = guest == null || guest.SimDescription == null ? null : guest.School;
                    Sim host = c == null ? null : c.SimToVisit;
                    if (host != null && lot != null && host.LotHome == lot && SfPairOld(guest))
                    {
                        if (!ShortcutOn("friendvisitstale")) PatchCounters()[kSfStale]++;
                        else
                        {
                            // what EA does when the next school day starts; then EA's usual way of greeting and choosing a host
                            c.SimToVisit = null;
                            if (host.School != null && host.School.SimToBringOver == guest) host.School.SimToBringOver = null;
                            sSfPaired.Remove(guest.SimDescription.SimDescriptionId);
                            PatchCounters()[kSfStale + 1]++;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSfStale + 2]++; }
                return CreateOrig(guest, lot);
            }
            public static VisitSituation CreateOrig(Sim guest, Lot lot) { return null; }
        }
    }
}
