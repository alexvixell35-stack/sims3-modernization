// The stepping rules of clock_hour (Handlers/StoveWallHandlers.cs), without game types: tools/harness/clock-hour-core.ts tests them.
using System;

namespace Ts3Agent
{
    public delegate int ClockInt();   // the game's mscorlib has no Func<T>
    public delegate string ClockStr();
    public delegate void ClockAct();

    public static class ClockHourCore
    {
        // Returns the hours added. Throws only on a real miss: a full walk (day set or step >= 24) that did not reach the target.
        // step < 24 leaves the rest for the next call; a kept hour (9 to 12 asked, already later that morning or afternoon) moves nothing.
        public static int Run(int want, int step, string day, bool exact, ClockInt hour, ClockStr today, ClockAct addHour, out bool kept)
        {
            int n = 0;
            kept = day.Length == 0 && !exact && want >= 9 && want <= 12 && hour() > want && hour() <= 16;
            while (!kept && (hour() != want || (day.Length > 0 && today() != day)) && n < (day.Length > 0 ? 168 : Math.Min(24, step))) { addHour(); n++; }
            if (!kept && (day.Length > 0 || step >= 24) && (hour() != want || (day.Length > 0 && today() != day))) throw new Exception("clock_hour: " + day + " " + want + " not reached");
            return n;
        }
    }
}
