using System;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // workleadclamp (tuning kWorkLeadClamp, ON by default, restores EA intent; docs/2815).
    //
    // [verified, decompiled Occupation / Career / WorkInRabbitHole / AlarmManager / Autonomy] Two hours before the shift EA's alarm
    // calls Occupation.CreateGoToWorkHandle (School has an inline twin of the same lead math), which sets the "time to go to work"
    // push at StartTime - AverageTimeToReachWork (clamped at "now"). The average is the mean of up to five recorded trip times with
    // no cap. The push (Career.RegularWorkDayGoToWorkHandle) adds WorkInRabbitHole once, result ignored, and the queue runs the
    // interaction's Test at insert: IsAllowedToWork() needs the cached HoursUntilWork <= NumHoursEarlyCanShowUpForWork (2 h shipped).
    // Once the average reaches 2 h the push is a 0 h alarm at StartTime - 2 h that fires on the next alarm pass, while the cached
    // hours-until-work comes from the Sim's own refresh, at most once a sim-minute for a Sim that is not the active one, almost
    // always taken before StartTime - 2 h (> 2): the Test fails, nothing is queued, nothing asks again (WorkInRabbitHole has no
    // autonomy commodities), the Sim misses the shift and records no new trip, so the bad history stays up to four work days.
    // Called any earlier (a lead above the window) the push fails every time.
    // Fix: the lead EA reads (Career.AverageTimeToReachWork, read only by those two lead computations) is capped at
    // NumHoursEarlyCanShowUpForWork - 5 sim-minutes, so EA's own push lands inside EA's own window. No tuning value changes,
    // nothing is saved (EA's history is left as it is). All Sims (EA-intent fix, nothing skipped or redirected).
    //
    // Counters: [30250] would (lead above the window, runtime switch off: EA's lead kept), [30251] fixed (lead capped),
    // [30252] errors. Check: WorkLeadClampChecks.cs.
    public static partial class Fixes
    {
        const int kWlcWould = 30250, kWlcFixed = 30251, kWlcErrors = 30252;
        const float kWlcMarginH = 5f / 60f;  // 5 sim-minutes inside the window: covers the up-to-one-minute stale HoursUntilWork

        static void ApplyWorkLeadClamp()
        {
            if (!ShortcutOn("workleadclamp")) return;
            Patch(typeof(Career), "get_AverageTimeToReachWork", Type.EmptyTypes, typeof(WlcHook), "AvgHook", "AvgOrig");
        }

        // Pure (also used by the check): the lead EA's push uses. EA's average when it fits the show-up-early window or the
        // switch is off; else the window minus the margin. A window not above the margin (0 for a plain Occupation) is left alone.
        internal static float WlcLead(float ea, float early, bool on)
        {
            float cap = early - kWlcMarginH;
            if (!on || cap <= 0f || ea <= cap) return ea;
            return cap;
        }

        public class WlcHook
        {
            public float AvgHook()
            {
                float ea = AvgOrig();
                try
                {
                    Career c = (Career)(object)this;
                    float early = c.NumHoursEarlyCanShowUpForWork;
                    if (WlcLead(ea, early, true) == ea) return ea;
                    int[] k = PatchCounters();
                    if (!ShortcutOn("workleadclamp")) { k[kWlcWould]++; return ea; }
                    k[kWlcFixed]++;
                    return WlcLead(ea, early, true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kWlcErrors]++; }
                return ea;
            }
            public float AvgOrig() { return 0f; } // receives Career.get_AverageTimeToReachWork's original body
        }
    }
}
