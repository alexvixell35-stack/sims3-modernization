using System;

namespace Ts3Fixes
{
    // docs/370 sec. 74 kCloudedRabbitHoleHousehold (default off, needs kCloudedRabbitHoleLive): the job / school lot of a household,
    // selected or unknown-scope Sim may stay clouded between commutes. Pure rules (offline self-test tools/selftest/rhhousehold).
    // Game code: CloudedRabbitHoleHousehold.cs.
    public static class CloudedRhHouseholdCore
    {
        // earliest commute alarm that reads the job building: the two-hour warning at start - 2 h [verified, docs/370 sec. 68.3];
        // the lot must be in before it, plus a page-in margin (a page-in is synchronous, ~0.1-1 s real; the margin covers game
        // speed 3 and a scan pass)
        public const double kAlarmLeadMinutes = 120;
        public const double kPageInMarginMinutes = 60;
        public const double kLeadMinutes = kAlarmLeadMinutes + kPageInMarginMinutes;
        // EA's end-of-day alarm runs at FinishTime + 0.016 h (fake-sick branch, anniversary reward read the building): the window
        // stays open this long past the shift end so those readers find the lot in and bound
        public const double kEndMarginMinutes = 15;

        // facts about the household-scope occupations one clouded row may host (every unknown fact fails closed)
        public struct Facts
        {
            public bool Known;            // all facts read without a throw
            public bool ReadersOk;        // every per-frame reader of the job building is classified and its guard installed
            public int AtLotOrInside;     // household-scope Sims on that lot or inside one of its rabbit holes
            public int Commuting;         // household-scope Sims routing / driving / in a carpool or school bus to it
            public int OnDemand;          // a pending on-demand page-in (manual Go to Work, interaction there, career event)
            public int ScheduleUnknown;   // household-scope occupations it may host without a readable schedule
            public int InWindow;          // household-scope occupations it may host whose commute window is open now
        }

        // null = the row may stay clouded now; else the reason it must be in
        public static string MustLoad(Facts f)
        {
            if (!f.Known) return "household rabbit hole facts unknown";
            if (!f.ReadersOk) return "household rabbit hole reader unclassified";
            if (f.AtLotOrInside > 0) return "household Sim at the job lot";
            if (f.Commuting > 0) return "household commute";
            if (f.OnDemand > 0) return "household on demand";
            if (f.ScheduleUnknown > 0) return "household schedule unknown";
            if (f.InWindow > 0) return "household commute window";
            return null;
        }

        // the commute window of one occupation: from start - kLeadMinutes to the end of the shift + kEndMarginMinutes, on a work day; a day off counts
        // only for yesterday's shift running past midnight; a lead crossing midnight may be tomorrow's: open (fail closed)
        public static bool InWindow(bool workDay, double nowHour, double startHour, double dayLengthHours)
        {
            if (dayLengthHours <= 0 || dayLengthHours >= 24) return true;
            double leadStart = startHour - kLeadMinutes / 60.0;
            bool overnightTail = startHour + dayLengthHours > 24 && nowHour < (startHour + dayLengthHours) % 24.0;
            if (!workDay && leadStart >= 0 && !overnightTail) return false;
            return CloudedReaderProxyCore.Due(nowHour, startHour, (startHour + dayLengthHours + kEndMarginMinutes / 60.0) % 24.0, kLeadMinutes);
        }

        // docs/370 §130 ProSports game day: the stadium row is in from the first game-day alarm that reads it (career or stadium)
        // minus the page-in margin to the take-home drop-off plus the end margin; not a game day = closed (the regular window still applies)
        public static bool GameDayWindow(bool gameDay, double nowHour, double firstAlarmHour, double endHour)
        {
            if (!gameDay) return false;
            return nowHour >= firstAlarmHour - kPageInMarginMinutes / 60.0 && nowHour <= endHour + kEndMarginMinutes / 60.0;
        }

        // page-in time of one shift (hours of day, may be negative = the evening before)
        public static double PageInHour(double startHour) { return startHour - kLeadMinutes / 60.0; }

        // late page-in: the Sim waited `waitMinutes` (sim) for the lot before it could leave. The late check sees the arrival
        // shifted back by exactly our wait, never more; a negative or unknown wait adds nothing
        public static double CompensatedArrivalHour(double arrivalHour, double waitMinutes)
        {
            if (!(waitMinutes > 0)) return arrivalHour;
            double h = arrivalHour - waitMinutes / 60.0;
            return h < 0 ? h + 24 : h;
        }

        // vanilla leave hour of one shift: EA's go-to-work alarm fires at start - AverageTimeToReachWork, never earlier than
        // start - 2 h (Career.RegularWorkDayGoToWorkHandle [verified]); our wait counts from here, so it is never over-credited
        // RhHhTick: a parked household worker whose commute window is open and whose leave hour has passed starts waiting (once)
        public static bool WaitStarts(bool parked, bool inWindow, double nowHour, double leaveHour, bool waiting)
        {
            return parked && inWindow && nowHour >= leaveHour && !waiting;
        }

        // Career.RegularWorkDayGoToWorkHandle (EA's go-to-work alarm of a job or a school), switches gotoworkstale and householdtargets.
        // kPushStale: the career is no longer its owner's job or school, or has no building or level. kPushWaiting: the wait for the lot is
        // queued already (EA's own check sees only its work interaction). A parked career is pushed: EA's push then gets the stand-in.
        public const int kPush = 0, kPushStale = 1, kPushWaiting = 2;
        public static int WorkPush(bool staleOn, bool targetsOn, bool ownersCareer, bool bound, bool hasLevel, bool parked, bool waiting)
        {
            if (targetsOn && parked && waiting) return kPushWaiting;
            if (!staleOn) return kPush;
            return ownersCareer && hasLevel && (bound || targetsOn && parked) ? kPush : kPushStale;
        }

        // did this wait begin in time (hours until the shift start at its first frame)? Later = vanilla is late too
        public static bool WaitInTime(double hoursUntilStart, double avgReachHours)
        {
            double lead = avgReachHours > 0 ? Math.Min(avgReachHours, kAlarmLeadMinutes / 60.0) : 0;
            return hoursUntilStart > 0 && hoursUntilStart >= lead - 5 / 60.0;
        }

        // the household Sim misses the start of work or school because the lot is out: one line per wait
        public static bool MissedStart(bool household, bool ownCareer, bool inTime, bool parked, bool shiftRuns, bool logged)
        {
            return household && ownCareer && inTime && parked && shiftRuns && !logged;
        }

        public static double LeaveHour(double startHour, double avgReachHours)
        {
            double lead = avgReachHours > 0 ? Math.Min(avgReachHours, kAlarmLeadMinutes / 60.0) : 0;
            return startHour - lead;
        }

        // Career.StartWorking compensation: EA pays hours since mTimeStartedWork (FinishWorking [verified]); moving the start back
        // by exactly our wait (never forward, never more) gives the vanilla pay
        public static long CompensatedStartTicks(long startedTicks, double waitMinutes, long ticksPerMinute)
        {
            if (startedTicks <= 0 || !(waitMinutes > 0) || ticksPerMinute <= 0) return startedTicks;
            long back = (long)(waitMinutes * ticksPerMinute);
            return back >= startedTicks ? startedTicks : startedTicks - back;
        }

        // work minutes lost to our wait: vanilla arrives `waitMinutes` earlier; only the part of that time after the shift start
        // was at-work time (EA accrues performance only between start and finish [verified, Career.UpdatePerformance])
        public static double LostWorkMinutes(double arriveHour, double startHour, double waitMinutes)
        {
            if (!(waitMinutes > 0) || arriveHour < 0) return 0;
            double lateMin = (arriveHour - startHour) * 60.0;
            if (lateMin < -12 * 60) lateMin += 24 * 60;   // shift start before midnight, arrival after
            if (lateMin <= 0) return 0;
            return Math.Min(lateMin, waitMinutes);
        }

        // performance EA would have added in those minutes: rate per hour x minutes / 60 (Career.UpdatePerformance adds
        // LastPerfChange x hours [verified]); [inferred] exact while the metrics do not change in those minutes
        public static double PerfCredit(double ratePerHour, double lostMinutes)
        {
            return lostMinutes > 0 ? ratePerHour * lostMinutes / 60.0 : 0;
        }

        // beeper handler threw a NullReferenceException: replace it by the stand-in only when it is the parked job's push (job
        // parked, EA's last block reached = marker field changed, the queue exists, the throw in the handler's own frame, or no
        // readable frame); anything else is rethrown as in vanilla
        public static bool BeepIsOurs(bool parked, bool markerChanged, bool queueOk, string topFrame)
        {
            if (!parked || !markerChanged || !queueOk) return false;
            return topFrame == null || topFrame == "BeeperEventHandler" || topFrame == "BeepOrig";
        }

        // reader classes (docs/370 sec. 74.2): G guarded from the mark record, S null-safe skip with no visible effect, P page-in
        // first, W reachable only while the lot is in by rule (at work, inside, commuting), F unclassified = household lots stay in
        public const char kGuarded = 'G', kSkip = 'S', kPageIn = 'P', kWorkOnly = 'W', kUnclassified = 'F';

        // every reader must be G/S/P/W with its hook installed when it needs one (G, S, P); any F or a missing hook = not ok
        public static bool ReadersOk(string classes, bool[] hookInstalled)
        {
            if (classes == null || hookInstalled == null || classes.Length != hookInstalled.Length || classes.Length == 0) return false;
            for (int i = 0; i < classes.Length; i++)
            {
                char c = classes[i];
                if (c == kWorkOnly) continue;
                if (c != kGuarded && c != kSkip && c != kPageIn) return false;
                if (!hookInstalled[i]) return false;
            }
            return true;
        }
    }
}
// check for the mutants: --check "node tools/selftest/rhhousehold/run.ts"
// mutant: ["a left job is pushed","return ownersCareer && hasLevel","return hasLevel"]
// mutant: ["a job whose lot is out is not pushed","(bound || targetsOn && parked) ?","bound ?"]
// mutant: ["a second wait is queued","if (targetsOn && parked && waiting) return kPushWaiting;",""]
// mutant: ["a late leave is logged as ours","&& hoursUntilStart >= lead - 5 / 60.0",""]
// mutant: ["a missed start of an NPC is logged","return household && ownCareer","return ownCareer"]
