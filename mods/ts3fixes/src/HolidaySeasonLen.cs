using System;
using System.Reflection;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Seasons;
using Sims3.Gameplay.Utilities;
using Sims3.Gameplay;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;

namespace Ts3Fixes
{
    // holidayseasonlen (tuning kHolidaySeasonLen, ON by default: restores EA's intended behavior; docs/2586). EA bug fix
    // [verified, decompiled HolidayManager, SeasonsManager.ProgressManager.SetSeasonLength / SetSeasonEnabled]: a length change
    // of the current season (Options) moves the expected season end and sends kCurrentSeasonLengthChanged;
    // HolidayManager.OnSeasonLengthChanged then runs SetUpHolidayManager: ClearCurrentHoliday (removes the holiday buff from
    // every actor, clears the alarms and the date) and CalculateDateTimeOfHoliday (new end - 2 days, Invalid only if past).
    // Nothing records that this season's holiday already ran (OnHolidayDone only clears), so lengthening the season after the
    // holiday schedules a second one (TNS, buff, NPC party, trick-or-treaters, winter work bonus), and any change on the
    // holiday itself ends it at once.
    // Fix: a prefix on OnSeasonLengthChanged. When the holiday has started and runs today, EA's reschedule is skipped (the
    // holiday, its buffs and its OnHolidayDone alarm stay). When this season's holiday already ran (no holiday, no date, and
    // EA's mCurrentSeason, set only when it scheduled this season's holiday, is the current season), it is skipped too, unless
    // an earlier length change of this season moved the pending holiday into the past before it ran (marked here, by season
    // start). A pending holiday, a disabled season and the season-transition path stay EA's. No tuning value changes; nothing
    // teleported or faked; EA's saved fields are only left as they are. The hook goes in only when on at load.
    // Counters [13660] reschedules skipped (holiday already ran), [13661] running holidays kept, [13662] pending holidays moved
    // into the past by a length change (marked), [13663] errors.
    public static partial class Fixes
    {
        const int kHslDone = 13660, kHslKept = 13661, kHslMovedPast = 13662, kHslErrors = 13663;
        static readonly FieldInfo sHslHoliday = typeof(HolidayManager).GetField("mCurrentHoliday", kInstAll);
        static readonly FieldInfo sHslStart = typeof(HolidayManager).GetField("mStartDateTimeOfHoliday", kInstAll);
        static readonly FieldInfo sHslSeason = typeof(HolidayManager).GetField("mCurrentSeason", kInstAll);
        static long sHslMovedPastSeason = -1;  // SeasonsManager.StartTime ticks of the season whose pending holiday a length change moved past

        static void ApplyHolidaySeasonLen()
        {
            if (!ShortcutOn("holidayseasonlen")) return;
            if (sHslHoliday == null || sHslStart == null || sHslSeason == null) { PatchCounters()[kHslErrors]++; return; }
            Patch(typeof(HolidayManager), "OnSeasonLengthChanged", typeof(HslHook), "ChangedHook", "ChangedOrig");
        }

        static bool HslStartValid(object hm) { return (DateAndTime)sHslStart.GetValue(hm) != DateAndTime.Invalid; }

        // Agent check: hooks, switch, EA's holiday state now, counters.
        public static string HolidaySeasonLenCheck(string what)
        {
            int[] c = PatchCounters();
            string state = "none";
            try
            {
                HolidayManager hm = HolidayManager.Instance;
                if (hm != null)
                    state = "holiday=" + (sHslHoliday.GetValue(hm) != null ? 1 : 0) + " date=" + (HslStartValid(hm) ? 1 : 0)
                        + " sameseason=" + ((Season)sHslSeason.GetValue(hm) == SeasonsManager.CurrentSeason ? 1 : 0);
            }
            catch (Exception e) { state = "read failed: " + e.GetType().Name; }
            return "holidayseasonlen " + what + ": hooks=" + EpSwapCount(typeof(HslHook)) + "/1 switch=" + (ShortcutOn("holidayseasonlen") ? 1 : 0)
                + " " + state + " done=" + c[kHslDone] + " kept=" + c[kHslKept] + " movedpast=" + c[kHslMovedPast] + " errors=" + c[kHslErrors];
        }

        // Swapped onto HolidayManager.OnSeasonLengthChanged: `this` is EA's holiday manager
        public class HslHook
        {
            public ListenerAction ChangedHook(Event e)
            {
                if (!ShortcutOn("holidayseasonlen")) return ChangedOrig(e);
                bool pending = false;
                long seasonStart = -1;
                try
                {
                    Season cur = SeasonsManager.CurrentSeason;
                    seasonStart = SeasonsManager.StartTime.Ticks;
                    bool holidaySet = sHslHoliday.GetValue(this) != null, startValid = HslStartValid(this);
                    bool started = startValid && SimClock.CurrentTicks >= ((DateAndTime)sHslStart.GetValue(this)).Ticks;
                    int d = HolidaySeasonLenCore.Decide(true, GameStates.IsInWorld(), SeasonsManager.GetSeasonEnabled(cur), holidaySet, startValid, started,
                        (Season)sHslSeason.GetValue(this) == cur, sHslMovedPastSeason == seasonStart);
                    if (d == HolidaySeasonLenCore.kKeepRunning) { PatchCounters()[kHslKept]++; return ListenerAction.Keep; }
                    if (d == HolidaySeasonLenCore.kSkipDone) { PatchCounters()[kHslDone]++; return ListenerAction.Keep; }
                    pending = holidaySet && startValid && !started;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHslErrors]++; }
                ListenerAction r = ChangedOrig(e);
                try
                {
                    if (HolidaySeasonLenCore.MovedPast(pending, HslStartValid(this)))
                    {
                        sHslMovedPastSeason = seasonStart;
                        PatchCounters()[kHslMovedPast]++;
                    }
                }
                catch (Exception) { PatchCounters()[kHslErrors]++; }
                return r;
            }
            public ListenerAction ChangedOrig(Event e) { return ListenerAction.Keep; } // receives HolidayManager.OnSeasonLengthChanged
        }
    }
}
