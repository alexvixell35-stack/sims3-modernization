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
    // into the past by a length change (marked), [13663] errors; [14550] would skip (holiday already ran, switch off at run
    // time, EA rescheduled), [14551] would keep (running holiday, switch off, EA ended it). The would detection is the same
    // read-only field reads as the on path (the event is rare: a season length change in Options).
    public static partial class Fixes
    {
        const int kHslDone = 13660, kHslKept = 13661, kHslMovedPast = 13662, kHslErrors = 13663, kHslWouldDone = 14550, kHslWouldKept = 14551;
        static readonly FieldInfo sHslHoliday = typeof(HolidayManager).GetField("mCurrentHoliday", kInstAll);
        static readonly FieldInfo sHslStart = typeof(HolidayManager).GetField("mStartDateTimeOfHoliday", kInstAll);
        static readonly FieldInfo sHslSeason = typeof(HolidayManager).GetField("mCurrentSeason", kInstAll);
        static long sHslMovedPastSeason = -1;  // SeasonsManager.StartTime ticks of the season whose pending holiday a length change moved past

        static void ApplyHolidaySeasonLen()
        {
            if (!ShortcutOn("holidayseasonlen")) return;
            if (sHslHoliday == null || sHslStart == null || sHslSeason == null) { PatchCounters()[kHslErrors]++; return; }
            Patch(typeof(HolidayManager), "OnSeasonLengthChanged", typeof(HslHook), "ChangedHook", "ChangedOrig");
            // The mark belongs to the game being played: an earlier save of the same season has the same start. A trip keeps it.
            World.OnWorldQuitEventHandler += delegate { if (!GameStates.IsTravelling) sHslMovedPastSeason = -1; };
        }

        static bool HslStartValid(object hm) { return (DateAndTime)sHslStart.GetValue(hm) != DateAndTime.Invalid; }

        // Agent check: hooks, switch, EA's holiday state now, counters.
        // "result": one log line with the would / fixed / errors counters (queue logRequire reads it from ts3native.log).
        public static string HolidaySeasonLenCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "holidayseasonlen result (switch " + (ShortcutOn("holidayseasonlen") ? "on" : "off") + "): would " + kHslWouldDone + "=" + c[kHslWouldDone]
                    + ", would " + kHslWouldKept + "=" + c[kHslWouldKept] + ", fixed " + kHslDone + "=" + c[kHslDone] + ", fixed " + kHslKept + "=" + c[kHslKept]
                    + ", errors " + kHslErrors + "=" + c[kHslErrors] + ", movedpast " + kHslMovedPast + "=" + c[kHslMovedPast];
                DiagLine(line);
                return line;
            }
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
                bool on = ShortcutOn("holidayseasonlen");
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
                    if (!on)
                    {
                        // switch flipped off after load: count what the fix would have done, EA's reschedule runs
                        if (d == HolidaySeasonLenCore.kKeepRunning) PatchCounters()[kHslWouldKept]++;
                        else if (d == HolidaySeasonLenCore.kSkipDone) PatchCounters()[kHslWouldDone]++;
                    }
                    else if (d == HolidaySeasonLenCore.kKeepRunning) { PatchCounters()[kHslKept]++; return ListenerAction.Keep; }
                    else if (d == HolidaySeasonLenCore.kSkipDone) { PatchCounters()[kHslDone]++; return ListenerAction.Keep; }
                    pending = holidaySet && startValid && !started;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHslErrors]++; }
                if (!on) return ChangedOrig(e);
                ListenerAction r = ChangedOrig(e);
                try
                {
                    if (HolidaySeasonLenCore.MovedPast(pending, HslStartValid(this)))
                    {
                        sHslMovedPastSeason = seasonStart;
                        PatchCounters()[kHslMovedPast]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kHslErrors]++; }
                return r;
            }
            public ListenerAction ChangedOrig(Event e) { return ListenerAction.Keep; } // receives HolidayManager.OnSeasonLengthChanged
        }
    }
}
