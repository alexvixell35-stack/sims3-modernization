using System;
using Ts3Agent;

static class ClockHourTest
{
    static int sHour, sDay;
    static readonly string[] Days = { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };
    static void Add() { if (++sHour == 24) { sHour = 0; sDay = (sDay + 1) % 7; } }
    static int Run(int from, int want, int step, string day, out bool kept, ClockAct add)
    {
        sHour = from; sDay = 0;
        return ClockHourCore.Run(want, step, day, false, delegate { return sHour; }, delegate { return Days[sDay]; }, add, out kept);
    }
    static void Is(bool ok, string what) { if (!ok) throw new Exception("FAIL: " + what); }
    static bool Throws(int want, string day, int step, ClockAct add) { bool k; try { Run(20, want, step, day, out k, add); return false; } catch (Exception) { return true; } }

    static int Main()
    {
        bool kept;
        Is(Run(2, 14, 1, "", out kept, Add) == 1 && sHour == 3 && !kept, "step mode with more than 1 h left returns, no throw");
        Is(Run(14, 10, 24, "", out kept, Add) == 0 && kept && sHour == 14, "kept hour moves nothing, no throw");
        Is(Run(20, 3, 24, "", out kept, Add) == 7 && sHour == 3, "full walk reaches the hour");
        Is(Run(20, 3, 1, "Wednesday", out kept, Add) == 55 && sDay == 3, "a day walk ignores step");
        Is(Throws(3, "", 24, delegate { }), "a stopped clock is a miss");
        Is(Throws(3, "Funday", 1, Add), "a day that never comes is a miss");
        Console.WriteLine("clock-hour-core selftest: PASS");
        return 0;
    }
}
