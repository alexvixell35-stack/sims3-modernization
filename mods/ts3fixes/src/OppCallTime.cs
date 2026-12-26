using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // oppcalltime (tuning kOppCallTime, ON by default: household opportunity calls ring at the drawn time of day; docs/3505).
    //
    // [verified, decompiled Sim.ScheduleOpportunityCall() / ScheduleOpportunityCall(int, int, float),
    // OpportunityManager.GetMinutesFromNowToPlaceOpportunityCall] the public overload draws a time of day between
    // PhoneService.HourItsTooEarlyToCall and HourItsTooLateToCall (minutes) and passes SimClock.Hours24 as the current hour; the
    // private overload sets the alarm to (numDays * 24 - currentHour) * 60 + minuteOfDay minutes. The minutes past the current
    // hour are dropped, so the call rings up to 59 sim-minutes after the drawn time, and can ring after HourItsTooLateToCall.
    // EA's own helper GetMinutesFromNowToPlaceOpportunityCall (PrivateEye, CelebrityManager) uses HoursPassedOfDay and has no
    // drift.
    // Fix: a swap of the private overload (installed only when on at load). When currentHour is the current hour (the public
    // overload's call), it computes the delay the way EA's helper does (drawn minute - minutes passed today + days, +1440 below
    // 30 minutes) and hands EA's body (0, 0, delay), which sets exactly that alarm. The debug call (0, 0, 60) and any other
    // caller run EA's body unchanged. Same draw, same distribution of days; no tuning changes.
    //
    // Counters: [34640] would (a call scheduled late, runtime switch off), [34641] scheduled on time, [34642] errors.
    // 34643-34647 spare. Check: OppCallTimeChecks.cs.
    public static partial class Fixes
    {
        const int kOctWould = 34640, kOctFixed = 34641, kOctErrors = 34642;

        static void ApplyOppCallTime()
        {
            if (!ShortcutOn("oppcalltime")) return;
            Patch(typeof(Sim), "ScheduleOpportunityCall", new Type[] { typeof(int), typeof(int), typeof(float) }, typeof(OctHook), "SchedHook", "SchedOrig");
        }

        // Pure (also used by the check): EA's delay (minutes) and the helper's delay for the same draw.
        internal static float OctEaDelay(int numDays, int currentHour, float minuteOfDay) { return ((float)numDays * 24f - (float)currentHour) * 60f + minuteOfDay; }
        internal static float OctDelay(int numDays, float minutesPassedToday, float minuteOfDay)
        {
            float d = minuteOfDay - minutesPassedToday + (float)numDays * 24f * 60f;
            if (d < 30f) d += 1440f;
            return d;
        }

        public class OctHook
        {
            public void SchedHook(int numDays, int currentHour, float hourToCallInMinutes)
            {
                bool mine = false;
                float delay = 0f, ea = 0f;
                try
                {
                    if (!(numDays == 0 && currentHour == 0) && currentHour == SimClock.Hours24)
                    {
                        float passed = SimClock.HoursPassedOfDay * 60f;
                        delay = OctDelay(numDays, passed, hourToCallInMinutes);
                        ea = OctEaDelay(numDays, currentHour, hourToCallInMinutes);
                        mine = Math.Abs(ea - delay) >= 1f;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kOctErrors]++; }
                if (!mine) { SchedOrig(numDays, currentHour, hourToCallInMinutes); return; }
                if (!ShortcutOn("oppcalltime")) { PatchCounters()[kOctWould]++; SchedOrig(numDays, currentHour, hourToCallInMinutes); return; }
                PatchCounters()[kOctFixed]++;
                SchedOrig(0, 0, delay);
            }
            public void SchedOrig(int numDays, int currentHour, float hourToCallInMinutes) { } // receives Sim.ScheduleOpportunityCall(int, int, float)'s body
        }
    }
}
