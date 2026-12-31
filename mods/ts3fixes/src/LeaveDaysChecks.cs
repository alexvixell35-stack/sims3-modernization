using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of LeaveDays.cs (docs/12657) and the frame of the three checks of that document. force: everything in one step, counters set to 0 first.
    // Real: EA's leave, its match alarms and GraduateSim. Forced: the clock (put back in the same step, so nothing runs in between), and a stand-in job made from
    // EA's own career data for the selected Sim (it has no alarms and is gone after the call).
    public static partial class Fixes
    {
        delegate string LvdForce(Sim me);

        static object LvdCheck(string sw, string what, int slot, LvdForce force)
        {
            string line = sw + " " + what + " (switch " + (ShortcutOn(sw) ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                Sim me = Sim.ActiveActor;
                if (what == "result") line += "would " + slot + "=" + c[slot] + ", done " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
                else if (me == null || me.Household == null || me.CareerManager == null) line += "no selected Sim; verdict: SETUP";
                else
                {
                    for (int i = 0; i < 5; i++) c[slot + i] = 0;
                    line += force(me);
                }
            }
            catch (ResetException) { throw; }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        const DaysOfTheWeek kLvdWeek = DaysOfTheWeek.Monday | DaysOfTheWeek.Tuesday | DaysOfTheWeek.Wednesday | DaysOfTheWeek.Thursday | DaysOfTheWeek.Friday;
        static readonly FieldInfo sLvdJob = typeof(CareerManager).GetField("mJob", kInstAll);

        static void LvdSet(object o, Type t, string field, object v) { t.GetField(field, kInstAll).SetValue(o, v); }

        // The clock to this weekday and hour at least a week from the start, so that every step of a check lies ahead of the last one.
        static void LvdClock(long start, int daysOn, DaysOfTheWeek day, float hour)
        {
            SimClock.TicksAdvanced = start;
            SimClock.TicksAdvanced = start + SimClock.ConvertToTicks(24f * daysOn + hour - SimClock.HoursPassedOfDay, TimeUnit.Hours);
            for (int i = 0; i < 7 && SimClock.CurrentDayOfWeek != day; i++) SimClock.TicksAdvanced += SimClock.ConvertToTicks(24f, TimeUnit.Hours);
        }

        // A job of EA's career data for this Sim, at the first level that fits.
        static Career LvdStandIn(Sim me, bool athlete)
        {
            FieldInfo shared = typeof(Career).GetField("SharedData", kInstAll);
            FieldInfo levels = shared.FieldType.GetField("CareerLevels", kInstAll);
            foreach (Occupation o in CareerManager.OccupationList)
            {
                Career c = o as Career;
                if (c == null || c is School || (c is ProSports) != athlete) continue;
                object data = shared.GetValue(c);
                Dictionary<string, Dictionary<int, CareerLevel>> all = data == null ? null : levels.GetValue(data) as Dictionary<string, Dictionary<int, CareerLevel>>;
                if (all == null) continue;
                foreach (KeyValuePair<string, Dictionary<int, CareerLevel>> branch in all)
                    foreach (CareerLevel l in branch.Value.Values)
                    {
                        if (!athlete && l.DaysToWork != kLvdWeek) continue;
                        Career job = (Career)c.Clone();
                        job.OwnerDescription = me.SimDescription;
                        LvdSet(job, typeof(Career), "mCurLevel", l);
                        LvdSet(job, typeof(Career), "mCurLevelVal", l.Level);
                        LvdSet(job, typeof(Career), "mCurLevelBranchName", branch.Key);
                        if (!athlete || ((ProSports)job).HasWinLossRecordMetric()) return job;
                    }
            }
            return null;
        }

        static void LvdCall(object o, Type t, string method) { ((LvdRun)Bind(typeof(LvdRun), o, t.GetMethod(method, kInstAll | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null)))(); }

        // Is he off on that shift? EA's own start of a shift, reduced to the part that takes the day.
        static bool LvdOffAtShift(Occupation o)
        {
            LvdCall(o, typeof(Occupation), "UpdateDaysOff");
            bool off = o.HasVacationOrLeave;
            sLvdTook.SetValue(o, false);
            return off;
        }

        static string LvdMatchForce(Sim me)
        {
            ProSports job = LvdStandIn(me, true) as ProSports;
            if (job == null) return "no athlete level with matches; verdict: SETUP";
            FieldInfo from = typeof(ProSports).GetField("kGameStartTime", kAnyAll), length = typeof(ProSports).GetField("kGameLength", kAnyAll), days = typeof(ProSports).GetField("kDaysToPlayGame", kAnyAll);
            float start = (float)from.GetValue(null), end = start + (float)length.GetValue(null);
            DaysOfTheWeek match = DaysOfTheWeek.None;
            foreach (DaysOfTheWeek d in (DaysOfTheWeek[])days.GetValue(null)) if ((job.CurLevel.DaysToWork & d) == 0) match = d;
            if (match == DaysOfTheWeek.None || end >= 24f || start < 3f) return "no match day that is not a training day; verdict: SETUP";
            LvdSet(job, typeof(ProSports), "mPlayInNextGame", true);
            long clock = SimClock.TicksAdvanced;
            object was = sLvdJob.GetValue(me.CareerManager);
            int first = me.FamilyFunds, paid, later, left, day = (int)(job.PayPerHourOrStipend * job.DayLength);
            if (day <= 0) return "a day of paid leave is worth " + day + "; verdict: SETUP";
            bool offAtMatch, offNext;
            DaysOfTheWeek next = SimClock.DayAfter(match);
            while ((job.CurLevel.DaysToWork & next) == 0) next = SimClock.DayAfter(next);
            sLvdJob.SetValue(me.CareerManager, job);
            try
            {
                LvdClock(clock, 7, match, start - 3f);
                if (!job.SpecialWorkDay || job.IsWorkDay || job.HasVacationOrLeave) return "match day " + job.SpecialWorkDay + ", shift " + job.IsWorkDay + "; verdict: SETUP";
                job.TakePaidTimeOff(1);
                LvdClock(clock, 7, match, start);
                LvdCall(job, typeof(ProSports), "GameDayStartAlarmHandler");
                offAtMatch = job.IsDayOff;
                LvdClock(clock, 7, match, end);
                LvdCall(job, typeof(ProSports), "GameDayEndAlarmHandler");
                paid = me.FamilyFunds - first;
                left = job.PaidDaysOff;
                // the next training from start to end: EA pays a day of paid leave at the end of a shift, so a second pay would come here
                SimClock.TicksAdvanced += SimClock.ConvertToTicks(24f, TimeUnit.Hours);
                LvdClock(SimClock.TicksAdvanced, 0, next, job.StartTime);
                LvdCall(job, typeof(Occupation), "UpdateDaysOff");
                offNext = job.HasVacationOrLeave;
                LvdClock(SimClock.TicksAdvanced, 0, next, job.FinishTime);
                if (SimClock.CurrentDayOfWeek != next) return "training on " + next + " ends on " + SimClock.CurrentDayOfWeek + "; verdict: SETUP";
                LvdSet(job, typeof(Career), "mSkippedDayOfWork", false);  // the training he goes to is not a skipped one
                LvdCall(job, typeof(ProSports), "RegularWorkDayEndAlarmHandler");
                later = me.FamilyFunds - first - paid;
            }
            finally
            {
                sLvdJob.SetValue(me.CareerManager, was);
                SimClock.TicksAdvanced = clock;
                me.ModifyFunds(first - me.FamilyFunds);
            }
            string s = "one paid day off for the match on " + match + ": off during it " + offAtMatch + ", days left after it " + left + ", paid " + paid + " of " + day + ", off for the training on " + next + " too: " + offNext + ", paid at the end of that training " + later;
            return s + "; verdict: " + (!offAtMatch ? "WRONG" : left == 1 && offNext && paid == 0 && later == day ? "BROKEN" : left == 0 && !offNext && paid == day && later == 0 ? "FIXED" : "WRONG");
        }

        // Graduation of the selected Sim ten minutes into this day. The days off in the account of the stand-in job afterwards; next: is he off at the next shift?
        static int LvdGraduation(Sim me, Occupation job, long clock, DaysOfTheWeek day, out bool next, out int family)
        {
            FieldInfo count = typeof(AlarmManager).GetField("mAlarmCounter", kInstAll), lot = typeof(AlarmManager).GetField("mLotId", kInstAll);
            uint before = (uint)count.GetValue(AlarmManager.Global);
            List<Occupation> all = LvdWithoutLeave(me.SimDescription);
            try
            {
                LvdClock(clock, 7, day, 0.17f);
                School.GraduateSim(me.SimDescription);
                int left = job.PaidDaysOff;
                family = 0;
                foreach (Occupation o in all) if (o != job && o.PaidDaysOff > 0) family++;
                LvdOffAtShift(job);  // the day of the ceremony: uses the day off up when it has a shift
                SimClock.TicksAdvanced += SimClock.ConvertToTicks(24f, TimeUnit.Hours);
                while (!job.IsWorkDay) SimClock.TicksAdvanced += SimClock.ConvertToTicks(24f, TimeUnit.Hours);
                next = LvdOffAtShift(job);
                return left;
            }
            finally
            {
                sGradTable.SetValue(null, null);
                for (uint n = (uint)count.GetValue(AlarmManager.Global); n > before; n--) AlarmManager.Global.RemoveAlarm(new AlarmHandle((ulong)lot.GetValue(AlarmManager.Global), n));
                SimClock.TicksAdvanced = clock;
                foreach (Occupation o in all) { sLvdPaid.SetValue(o, 0); o.SetHoursUntilWork(); }
            }
        }

        static string LvdGradForce(Sim me)
        {
            Career job = LvdStandIn(me, false);
            if (job == null || sGradTable == null || sGradTable.GetValue(null) != null) return "job from Monday to Friday " + (job != null) + ", or a graduation is on; verdict: SETUP";
            long clock = SimClock.TicksAdvanced;
            object was = sLvdJob.GetValue(me.CareerManager);
            int sat, wed, family, family2;
            bool satNext, wedNext;
            sLvdJob.SetValue(me.CareerManager, job);
            try
            {
                sat = LvdGraduation(me, job, clock, DaysOfTheWeek.Saturday, out satNext, out family);
                wed = LvdGraduation(me, job, clock, DaysOfTheWeek.Wednesday, out wedNext, out family2);
            }
            finally { sLvdJob.SetValue(me.CareerManager, was); }
            string s = "a job from Monday to Friday; graduation on Saturday: days off given " + sat + ", off on the next working day " + satNext + ", others of the family " + family
                + "; on Wednesday: days off given " + wed + ", off on the next working day " + wedNext + ", others " + family2;
            return s + "; verdict: " + (wed == 0 ? "SETUP" : wed != 1 || wedNext ? "WRONG" : sat == 1 && satNext ? "BROKEN" : sat == 0 && !satNext ? "FIXED" : "WRONG");
        }

        public static object MatchSickDayCheck(string what) { return LvdCheck("matchsickday", what, kLvdMatch, LvdMatchForce); }
        public static object WeekendGraduationCheck(string what) { return LvdCheck("weekendgraduation", what, kLvdGrad, LvdGradForce); }
    }
}
