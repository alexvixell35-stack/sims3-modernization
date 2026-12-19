using System;
using System.Reflection;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // docs/2158, holidaydaycount (kHolidayDayCount, default off). Rule in HolidayDaysCore.cs.
    // [verified, decompiled + ilspycmd] HolidayManager.HowManyDaysUntilAHoliday finds today's midnight as
    //   SimClock.Subtract(now, Hours, now.Hour): Hour is (float)ticks * 0.00044444445f % 24 and the subtraction truncates
    //   hour * 2250 to whole ticks, so the result often lands a tick after midnight. On the holiday itself the holiday start
    //   (midnight) minus that "midnight" is then negative and the method answers -1 (no holiday). Then (float)ticks of the
    //   difference times 1.8518518E-05f is cast to int, so a whole-day difference can truncate a day down.
    //   TrickOrTreatSituation.CanTrickOrTreat (shipped kTrickOrTreatUseHolidayCheck True, 1 day before) reads it: on Spooky
    //   Day "Trick or Treat" (lot) and "Get Into Costume" come and go by the minute, and a Sim in a trick-or-treat costume
    //   who steps outside changes out of it (Sim.GetOutfitForClothingChange); with double rounding it can open 2 days early.
    // Fix: the same answer from whole day indices (ticks / ticks per day). EA's answer stays whenever there is no holiday,
    //   Seasons is off, or the stored start is not within a sim-minute of a midnight. Nothing saved; applies to all Sims.
    // Counters: [11000] answers changed, [11001] answers that would change (switch off), [11002] EA kept (start not a
    //   midnight / bad tick rate), [11003] errors.
    public static partial class Fixes
    {
        static readonly FieldInfo sHdStart = typeof(HolidayManager).GetField("mStartDateTimeOfHoliday", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly long sHdTicksPerDay = SimClock.ConvertToTicks(1f, TimeUnit.Days);

        static void ApplyHolidayDayCount()
        {
            if (sHdStart == null || sHdStart.FieldType != typeof(DateAndTime)) { AppliedLog().Add("holidaydaycount: not found: HolidayManager.mStartDateTimeOfHoliday"); return; }
            Patch(typeof(HolidayManager), "HowManyDaysUntilAHoliday", Type.EmptyTypes, typeof(HdDaysHook), "DaysHook", "DaysOrig");
        }

        // The fixed answer for EA's, or EA's when the rule cannot decide. Counts as the hook does when count is true.
        static int HdAnswer(HolidayManager hm, int ea, bool count)
        {
            if (hm == null || !SeasonsManager.Enabled) return ea;
            DateAndTime start = (DateAndTime)sHdStart.GetValue(hm);
            if (start.Ticks == 0L) return ea;
            int r = HolidayDaysCore.DaysUntil(start.Ticks, SimClock.CurrentTicks, sHdTicksPerDay, ea);
            if (count && r == ea && HolidayDaysCore.DaysUntil(start.Ticks, SimClock.CurrentTicks, sHdTicksPerDay, int.MinValue) == int.MinValue) PatchCounters()[11002]++;
            return r;
        }

        public class HdDaysHook
        {
            public int DaysHook()
            {
                int ea = DaysOrig();
                try
                {
                    int r = HdAnswer((HolidayManager)(object)this, ea, true);
                    if (r == ea) return ea;
                    if (!ShortcutOn("holidaydaycount")) { PatchCounters()[11001]++; return ea; }
                    PatchCounters()[11000]++;
                    return r;
                }
                catch (Exception) { PatchCounters()[11003]++; return ea; }
            }
            public int DaysOrig() { return -1; } // receives HolidayManager.HowManyDaysUntilAHoliday's original body
        }

        // EA's midnight arithmetic replayed with EA's own SimClock / DateAndTime over every sim-minute of a day.
        static int HdEaDays(long holidayTicks, long nowTicks)
        {
            DateAndTime now = new DateAndTime(nowTicks);
            DateAndTime date = SimClock.Subtract(now, TimeUnit.Hours, now.Hour);
            float num = SimClock.ConvertFromTicks(holidayTicks - date.Ticks, TimeUnit.Days);
            return num < 0f ? -1 : (int)num;
        }

        // 'run': EA's formula and the rule over the holiday day and the two days before it (a synthetic holiday 30 days
        //   from now, then the live one if any), read-only. verdict BROKEN (switch off) / FIXED (on) when EA's formula
        //   misses at least one minute. 'result': counters and the live answer.
        public static string HolidayDayCountCheck(string op)
        {
            try
            {
                bool on = ShortcutOn("holidaydaycount");
                int[] c = PatchCounters();
                string cnt = " changed=" + c[11000] + " wouldchange=" + c[11001] + " eakept=" + c[11002] + " errors=" + c[11003];
                HolidayManager hm = HolidayManager.Instance;
                if (op == "result")
                    return "holidaydaycount: result hooks=" + EpSwapCount(typeof(HdDaysHook)) + "/1 on=" + (on ? 1 : 0) + cnt
                        + " live=" + (hm == null ? "none" : hm.HowManyDaysUntilAHoliday().ToString())
                        + " members=" + (sHdStart != null ? "found" : "missing") + " ticksPerDay=" + sHdTicksPerDay;
                if (op != "run") return "holidaydaycount <run|result>";
                long day = sHdTicksPerDay;
                long holiday = (SimClock.CurrentTicks / day + 30) * day;
                long step = SimClock.ConvertToTicks(1f, TimeUnit.Minutes);
                int eaMiss = 0, fixMiss = 0, minutes = 0;
                for (int back = 0; back <= 2; back++)
                {
                    long dayStart = holiday - back * day;
                    for (long t = dayStart; t < dayStart + day; t += step)
                    {
                        minutes++;
                        if (HdEaDays(holiday, t) != back) eaMiss++;
                        if (HolidayDaysCore.DaysUntil(holiday, t, day, -2) != back) fixMiss++;
                    }
                }
                string verdict = eaMiss == 0 ? "NOT SHOWN" : (fixMiss != 0 ? "FIX WRONG" : (on ? "FIXED" : "BROKEN"));
                return "holidaydaycount: verdict: " + verdict + " minutes=" + minutes + " eaWrong=" + eaMiss + " ruleWrong=" + fixMiss
                    + " controls " + (fixMiss == 0 ? "ok" : "FAIL") + cnt;
            }
            catch (Exception e) { return "holidaydaycount: error " + e.GetType().Name; }
        }
    }
}
