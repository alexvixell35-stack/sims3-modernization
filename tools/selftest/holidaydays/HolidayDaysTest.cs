using System;
using Ts3Fixes;

// Offline checks of HolidayDaysCore (mods/ts3fixes/src/HolidayDaysCore.cs, docs/2158). EA's float midnight as the mutant.
static class HolidayDaysTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    const long kDay = 54000, kHour = 2250;

    // EA's HowManyDaysUntilAHoliday arithmetic in float (the game's types; the JIT may keep more precision).
    static int Ea(long holiday, long now)
    {
        float hour = ((float)now * 0.00044444445f) % 24f;
        long date = now - (long)(hour * 2250f);
        float num = (float)(holiday - date) * 1.8518518E-05f;
        return num < 0f ? -1 : (int)num;
    }

    static int Main()
    {
        long holiday = 120 * kDay;
        int eaWrong = 0, fixWrong = 0;
        for (int back = -1; back <= 3; back++)
        {
            long start = holiday - back * kDay;
            for (long t = start; t < start + kDay; t += 37)
            {
                int want = back < 0 ? -1 : back;
                if (Ea(holiday, t) != want) eaWrong++;
                if (HolidayDaysCore.DaysUntil(holiday, t, kDay, -2) != want) fixWrong++;
            }
        }
        Check(fixWrong == 0, "rule gives whole days on every minute of the holiday, the 3 days before and the day after");
        Check(eaWrong > 0, "EA's float midnight misses some minutes (mutant must be caught)");
        Check(HolidayDaysCore.DaysUntil(holiday + 1, holiday + 10 * kHour, kDay, 7) == 0, "start a tick after midnight still counts as that day");
        Check(HolidayDaysCore.DaysUntil(holiday - 1, holiday + 10 * kHour, kDay, 7) == 0, "start a tick before midnight still counts as that day");
        Check(HolidayDaysCore.DaysUntil(holiday + 8 * kHour, holiday, kDay, 7) == 7, "start not at a midnight keeps EA's answer");
        Check(HolidayDaysCore.DaysUntil(0, holiday, kDay, -1) == -1, "no holiday (Invalid) keeps EA's answer");
        Check(HolidayDaysCore.DaysUntil(holiday, holiday, 0, 5) == 5, "bad tick rate keeps EA's answer");
        Check(HolidayDaysCore.DaysUntil(holiday, holiday + kDay, kDay, 5) == -1, "the day after: -1");
        Console.WriteLine("holidaydays: " + (sRun - sFail) + "/" + sRun + " pass (EA wrong on " + eaWrong + " minutes)");
        return sFail == 0 ? 0 : 1;
    }
}
