namespace Ts3Fixes
{
    // Game-independent rule of holidayseasonlen (HolidaySeasonLen.cs, docs/2586). Self-check: tools/selftest/holidayseasonlen.
    public static class HolidaySeasonLenCore
    {
        public const int kEa = 0;          // EA's SetUpHolidayManager runs (holiday pending: it moves with the new season end)
        public const int kKeepRunning = 1; // the holiday is today and has started: EA would clear its buffs and schedule another
        public const int kSkipDone = 2;    // this season's holiday already ran (OnHolidayDone): EA would schedule a second one

        // State of EA's HolidayManager when the current season's length changes (kCurrentSeasonLengthChanged).
        // holidaySet: mCurrentHoliday != null; startValid: mStartDateTimeOfHoliday valid; started: now >= that start;
        // sameSeason: mCurrentSeason == the current season (EA sets it only when it schedules this season's holiday);
        // movedPast: our mark that a length change of this season moved a pending holiday into the past (it never ran).
        // mutant: ["second holiday scheduled","if (!holidaySet && !startValid && sameSeason && !movedPast) return kSkipDone;",""]
        public static int Decide(bool on, bool inWorld, bool seasonEnabled, bool holidaySet, bool startValid, bool started, bool sameSeason, bool movedPast)
        {
            if (!on || !inWorld || !seasonEnabled) return kEa;
            if (holidaySet && startValid && started) return kKeepRunning;
            if (!holidaySet && !startValid && sameSeason && !movedPast) return kSkipDone;
            return kEa;
        }

        // After EA ran: did it move a pending holiday of this season into the past (so it never ran)?
        public static bool MovedPast(bool pendingBefore, bool startValidAfter)
        {
            return pendingBefore && !startValidAfter;
        }
    }
}
