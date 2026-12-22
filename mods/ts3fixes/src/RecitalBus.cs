using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // recitalbus (tuning kRecitalBus, ON by default, restores EA intent; docs/2813).
    //
    // [verified, decompiled Sims3.Gameplay.Careers] The recital reward (AfterschoolActivity.GiveActivityRecitalReward) only
    // records the activity type as completed on the school (AddCompletedRecitalType; the teen recital records every teen
    // activity); the activity stays in School.AfterschoolActivities until the player quits it. EA's school day then treats a
    // completed activity as none: GoToSchoolInRabbitHole.GetAfterschoolActivity sets hasAfterschoolActivity only when
    // !HasCompletedRecitalForType, so the child or teen leaves at the bell. Two callers still test the raw list:
    //   - School.PickUpYoungsters (the take-home rider list of SchoolElementary / SchoolHigh.PickUpChildren) skips a Sim
    //     with HasAfterschoolActivityOnDays(today), so the school bus leaves without the Sim on every former activity day
    //     and nothing sends the Sim home (the go-home push after an activity needs a real activity);
    //   - AfterschoolActivity.DoesJobConflictWithActivities (the teen part-time job test of GetJobInRabbitHole) still
    //     counts the finished activity, so it keeps refusing jobs on its days.
    // Fix, both with EA's own HasCompletedRecitalForType test:
    //   - while PickUpYoungsters runs, HasAfterschoolActivityOnDays counts only activities whose recital is not completed;
    //   - DoesJobConflictWithActivities: when EA says "conflict" and a completed activity is on the list, the same test
    //     is repeated without the completed activities (EA's own times and days).
    // Household Sims by design (EA bug fix, never a player order: the bus and the job test only).
    //
    // Counters: [30230] would (a completed activity decided the answer, runtime switch off), [30231] fixed (rider kept /
    // job allowed), [30232] errors, [30233] spare. Check: Fixes.RecitalBusCheck.
    public static partial class Fixes
    {
        const int kRbWould = 30230, kRbFixed = 30231, kRbErrors = 30232;
        static int sRbPickup;  // > 0 while School.PickUpYoungsters runs (EA's sim thread only)

        static void ApplyRecitalBus()
        {
            if (!ShortcutOn("recitalbus")) return;
            Patch(typeof(School), "PickUpYoungsters", typeof(RbHook), "PickHook", "PickOrig");
            Patch(typeof(AfterschoolActivity), "HasAfterschoolActivityOnDays", typeof(RbHook), "DaysHook", "DaysOrig");
            Patch(typeof(AfterschoolActivity), "DoesJobConflictWithActivities", typeof(RbHook), "JobHook", "JobOrig");
        }

        // Pure (also used by the check): does an activity count? A completed one counts only with the switch off.
        internal static bool RbCounts(bool completed, bool on)
        {
            return !completed || !on;
        }

        // EA's HasAfterschoolActivityOnDays loop with the completed test: 0 none, 1 a live activity, 2 only completed ones.
        static int RbDays(School school, DaysOfTheWeek days)
        {
            List<AfterschoolActivity> list = school == null ? null : school.AfterschoolActivities;
            if (list == null) return 0;
            int r = 0;
            foreach (AfterschoolActivity item in list)
            {
                if (item == null || (item.DaysForActivity & days) == 0) continue;
                if (!AfterschoolActivity.HasCompletedRecitalForType(school, item.CurrentActivityType)) return 1;
                r = 2;
            }
            return r;
        }

        // EA's DoesJobConflictWithActivities loop with the completed test: 0 no conflict, 1 a live one, 2 only completed ones.
        static int RbJob(School school, Career career)
        {
            CareerLevel level = career.Level1;
            List<AfterschoolActivity> list = school.AfterschoolActivities;
            if (level == null || list == null) return 1;
            float start = GameUtils.IsDowntownWorld() ? level.DowntownStartTime : level.StartTime;
            float end = school.CurLevel.FinishTime() + AfterschoolActivity.kAfterschoolActivityLength + AfterschoolActivity.kBufferTimeBetweenActivityAndJobStarting;
            if (end <= start) return 0;
            int r = 0;
            foreach (AfterschoolActivity item in list)
            {
                if (item == null || (AfterschoolActivity.GetDaysForActivityType(item.CurrentActivityType) & level.DaysToWork) == 0) continue;
                if (!AfterschoolActivity.HasCompletedRecitalForType(school, item.CurrentActivityType)) return 1;
                r = 2;
            }
            return r;
        }

        public class RbHook
        {
            public List<Sim> PickHook(Lot startLot, Lot destLot, bool bCheckCurrentLot, CASAgeGenderFlags age)
            {
                sRbPickup++;
                try { return PickOrig(startLot, destLot, bCheckCurrentLot, age); }
                finally { sRbPickup--; }
            }
            public List<Sim> PickOrig(Lot startLot, Lot destLot, bool bCheckCurrentLot, CASAgeGenderFlags age) { return null; } // receives School.PickUpYoungsters' original body

            public static bool DaysHook(Sim actor, DaysOfTheWeek daysToCheck)
            {
                bool ea = DaysOrig(actor, daysToCheck);
                if (!ea || sRbPickup <= 0) return ea;
                try
                {
                    if (RbDays(actor.School, daysToCheck) != 2) return ea;
                    int[] c = PatchCounters();
                    if (RbCounts(true, ShortcutOn("recitalbus"))) { c[kRbWould]++; return ea; }
                    c[kRbFixed]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRbErrors]++; }
                return ea;
            }
            public static bool DaysOrig(Sim actor, DaysOfTheWeek daysToCheck) { return false; } // receives AfterschoolActivity.HasAfterschoolActivityOnDays' original body

            public static bool JobHook(Sim actor, Career career)
            {
                bool ea = JobOrig(actor, career);
                if (!ea) return false;
                try
                {
                    School school = actor == null ? null : actor.School;
                    if (school == null || career == null || school.CurLevel == null || RbJob(school, career) != 2) return ea;
                    int[] c = PatchCounters();
                    if (RbCounts(true, ShortcutOn("recitalbus"))) { c[kRbWould]++; return ea; }
                    c[kRbFixed]++;
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kRbErrors]++; }
                return ea;
            }
            public static bool JobOrig(Sim actor, Career career) { return false; } // receives AfterschoolActivity.DoesJobConflictWithActivities' original body
        }

        // recitalbus harness check (docs/2813). Read-only.
        //   run     the rule rows; result  one line "recitalbus result (switch on|off): would 30230=, fixed 30231=,
        //   errors 30232=" (also to ts3native.log for the queue's logRequire)
        public static object RecitalBusCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("recitalbus");
            string counters = "would 30230=" + c[kRbWould] + ", fixed 30231=" + c[kRbFixed] + ", errors 30232=" + c[kRbErrors];
            if (what == "result")
            {
                string line = "recitalbus result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "recitalbus <run|result>";
            bool rows = RbCounts(false, true) && RbCounts(false, false) && RbCounts(true, false) && !RbCounts(true, true);
            return "recitalbus check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
