using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.ChildAndTeenUpdates;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // boardreload (docs/2292, tuning kBoardReload, on). The boarding school car is on its way or waits at the save: after the load its driver's interaction
    // ends within seconds, as the school bus driver's does (docs/2287). EA's OnFailure then takes the child out of the school. The tuition is gone, without a message.
    // The pick-ups in the save are noted at the load. For 15 sim minutes, one that ended with the child still at home is started again, with the enrolment that was paid.
    // bsrefund gives nothing back here: the school data it reads is not saved.
    public static partial class Fixes
    {
        sealed class BrlPickup { public BoardingSchoolPickUpSituation Ride; public Sim Student; public BoardingSchool.BoardingSchoolTypes School; }
        static readonly List<BrlPickup> sBrlRides = new List<BrlPickup>();
        static string sBrlLast = "not run yet";
        const int kBrlChecks = 5;       // one every 3 sim minutes
        static int sBrlLeft;

        static void ApplyBoardingReload()
        {
            World.OnWorldLoadFinishedEventHandler -= BrlWorldLoaded;
            World.OnWorldLoadFinishedEventHandler += BrlWorldLoaded;
        }

        static void BrlWorldLoaded(object sender, EventArgs e)
        {
            sBrlRides.Clear();
            sBrlLast = "boardreload: off";
            if (!ShortcutOn("boardreload")) return;
            foreach (Situation s in Situation.sAllSituations)
            {
                BoardingSchoolPickUpSituation ride = s as BoardingSchoolPickUpSituation;
                if (ride == null || ride.Student == null || !ride.Student.SimDescription.IsEnrolledInBoardingSchool()) continue;
                // ride.BSD is empty after a load, so the school comes from the pupil
                BrlPickup p = new BrlPickup(); p.Ride = ride; p.Student = ride.Student; p.School = ride.Student.SimDescription.BoardingSchool.CurrentSchoolType;
                sBrlRides.Add(p);
            }
            sBrlLast = "boardreload: " + sBrlRides.Count + " pick-up(s) in the save";
            sBrlLeft = kBrlChecks;
            if (sBrlRides.Count > 0) BrlLater();
        }

        static void BrlLater() { AlarmManager.Global.AddAlarm(3f, TimeUnit.Minutes, BrlCheck, "ts3fixes boardreload", AlarmType.NeverPersisted, null); }

        static void BrlCheck()
        {
            for (int i = sBrlRides.Count - 1; i >= 0; i--)
            {
                BrlPickup p = sBrlRides[i];
                if (Situation.sAllSituations.Contains(p.Ride)) continue;
                sBrlRides.RemoveAt(i);
                try { BrlAgain(p); }
                catch (Exception ex) { DiagLine(sBrlLast = "boardreload: error " + ex.GetType().Name + " " + ex.Message); }
            }
            if (sBrlRides.Count > 0 && --sBrlLeft > 0) BrlLater();
        }

        static void BrlAgain(BrlPickup p)
        {
            Sim s = p.Student;
            if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.LotHome == null || !ShortcutOn("boardreload")) return;
            SimDescription d = s.SimDescription;
            if (d.CreatedSim != s || d.BoardingSchool == null || !(d.Child || d.Teen)) return;
            if (d.BoardingSchool.IsEnrolled && d.BoardingSchool.CurrentSchoolType != p.School) return;
            BoardingSchool.BoardingSchoolData school;
            if (!BoardingSchool.BoardingSchoolData.sBoardingSchoolDataList.TryGetValue(p.School, out school)) return;
            if (s.School != null) s.School.LeaveJob(false, Career.LeaveJobReason.kJobBecameInvalid);   // as SchedulePickUp does
            d.BoardingSchool.CurrentSchoolType = p.School;
            BoardingSchoolPickUpSituation.Create(s.LotHome, s, school);
            DiagLine(sBrlLast = "boardreload: a new car comes for " + s.FullName);
        }

        // Check: reflect_call Ts3Fixes.Fixes.BoardingReloadState
        public static string BoardingReloadState() { return sBrlLast; }
    }
}
