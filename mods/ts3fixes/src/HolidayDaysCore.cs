namespace Ts3Fixes
{
    // Game-independent rule of HolidayDays.cs (docs/2158). Self-check: tools/selftest/holidaydays.
    public static class HolidayDaysCore
    {
        // Sim-minutes of slack around midnight for the stored holiday start (EA builds it with the same float
        // arithmetic, so it can sit a tick or two off midnight). Past this, the start is not a midnight: keep EA's answer.
        public const long kMidnightSlackTicks = 38;

        // Whole days from today to the holiday day, as EA's HowManyDaysUntilAHoliday means it (0 on the holiday itself,
        // -1 once it is over), from day indices instead of float hours. ticksPerDay is SimClock's (54000 in every
        // shipped build). Returns ea when it cannot decide: no holiday, a start that is not a midnight, a bad tick rate.
        public static int DaysUntil(long holidayTicks, long nowTicks, long ticksPerDay, int ea)
        {
            if (holidayTicks <= 0 || nowTicks < 0 || ticksPerDay <= 0) return ea;
            long holidayDay = (holidayTicks + ticksPerDay / 2) / ticksPerDay;
            long off = holidayTicks - holidayDay * ticksPerDay;
            if (off > kMidnightSlackTicks || off < -kMidnightSlackTicks) return ea;
            long days = holidayDay - nowTicks / ticksPerDay;
            if (days < 0) return -1;
            if (days > int.MaxValue) return ea;
            return (int)days;
        }
    }
}
