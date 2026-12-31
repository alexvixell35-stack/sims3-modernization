using System;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of FireworkToday.cs (docs/12648). Real: a city hall, EA's order for 20:00 and its whole part inside. Forced: the clock (18:10, 19:30, 20:20; put
    // back in the same step) and the end of the 20 minutes inside. The booking, the alarms and the money are put back; no show starts.
    public static partial class Fixes
    {
        delegate bool FwtInside();

        // The order as if the Sim got there at this hour. show, warn: hours until the alarms (0 = none).
        static string FwtOrder(Sim me, CityHall hall, float hour, out float show, out float warn, out int shown)
        {
            FieldInfo exit = typeof(Sim).GetField("mExitReason", kInstAll), set = typeof(CityHall).GetField("mFireworkShowScheduled", kInstAll), by = typeof(CityHall).GetField("mFireworkSchedulerName", kInstAll);
            object exitWas = exit.GetValue(me), byWas = by.GetValue(hall), timeWas = sFwtTime.GetValue(hall), showWas = sFwtShow.GetValue(hall), warnWas = sFwtWarn.GetValue(hall);
            int funds = me.Household.FamilyFunds, before = sFwtShown;
            long clock = SimClock.TicksAdvanced;
            sFwtShow.SetValue(hall, AlarmHandle.kInvalidHandle);
            sFwtWarn.SetValue(hall, AlarmHandle.kInvalidHandle);
            try
            {
                WklClock(hour);
                InteractionInstance i = new CityHall.ScheduleFireworkShow.ScheduleFireworkDefinition("", "check", 20f).CreateInstance(hall, me, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                exit.SetValue(me, ExitReason.Finished);
                ((FwtInside)Bind(typeof(FwtInside), i, typeof(CityHall.ScheduleFireworkShow).GetMethod("InRabbitHole", kInstAll)))();
                show = AlarmManager.Global.GetTimeLeft((AlarmHandle)sFwtShow.GetValue(hall), TimeUnit.Hours);
                warn = AlarmManager.Global.GetTimeLeft((AlarmHandle)sFwtWarn.GetValue(hall), TimeUnit.Hours);
                shown = sFwtShown - before;
                return "at " + hour.ToString("0.00") + ": show in " + show.ToString("0.0") + " h, reminder in " + warn.ToString("0.0") + " h, notices now " + shown + "; ";
            }
            finally
            {
                AlarmManager.Global.RemoveAlarm((AlarmHandle)sFwtShow.GetValue(hall));
                AlarmManager.Global.RemoveAlarm((AlarmHandle)sFwtWarn.GetValue(hall));
                sFwtShow.SetValue(hall, showWas);
                sFwtWarn.SetValue(hall, warnWas);
                sFwtTime.SetValue(hall, timeWas);
                by.SetValue(hall, byWas);
                set.SetValue(hall, false);
                exit.SetValue(me, exitWas);
                SimClock.TicksAdvanced = clock;
                me.Household.ModifyFamilyFunds(funds - me.Household.FamilyFunds);
            }
        }

        static string FwtForce(Sim me)
        {
            CityHall hall = null;
            foreach (CityHall h in Sims3.Gameplay.Queries.GetObjects<CityHall>()) { hall = h; break; }
            if (hall == null) return "no city hall in this world; verdict: SETUP";
            if ((bool)typeof(CityHall).GetField("mFireworkShowScheduled", kInstAll).GetValue(hall)) return "a show is booked already; verdict: SETUP";
            float s0, w0, s1, w1, s2, w2;
            int n0, n1, n2;
            string line = FwtOrder(me, hall, 18.17f, out s0, out w0, out n0) + FwtOrder(me, hall, 19.5f, out s1, out w1, out n1) + FwtOrder(me, hall, 20.33f, out s2, out w2, out n2);
            bool well = s0 > 1.5f && s0 < 2.1f && w0 > 0.5f && w0 < 1.1f && n0 == 0 && s1 > 0.2f && s1 < 0.8f && w1 == 0f && n1 == 1;
            bool bad = s2 > 24f && w2 == 0f && n2 == 1, good = s2 > 23f && s2 < 24f && w2 > 22f && w2 < 23f && n2 == 0;
            return line + "in time as before: " + well + "; verdict: " + (!well ? "WRONG" : bad ? "BROKEN" : good ? "FIXED" : "WRONG");
        }

        public static object FireworkTodayCheck(string what) { return WklCheck("fireworktoday", what, kFwt, FwtForce); }
    }
}
