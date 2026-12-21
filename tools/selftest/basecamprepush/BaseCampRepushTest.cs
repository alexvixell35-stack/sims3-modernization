using System;
using Ts3Fixes;

// Offline self-check of BaseCampRepushCore (docs/2583).
static class BaseCampRepushTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        Check(BaseCampRepushCore.Decide(false, true, true, true, false, false, true) == BaseCampRepushCore.kEa, "off: EA");
        Check(BaseCampRepushCore.Decide(true, true, true, false, false, false, true) == BaseCampRepushCore.kEa, "day: EA");
        Check(BaseCampRepushCore.Decide(true, true, true, true, false, false, false) == BaseCampRepushCore.kEa, "night, no trip yet: EA pushes it");
        Check(BaseCampRepushCore.Decide(true, true, true, true, false, false, true) == BaseCampRepushCore.kKeepTrip, "night, trip under way: kept");
        Check(BaseCampRepushCore.Decide(true, true, true, true, false, true, true) == BaseCampRepushCore.kEa, "at the camp: EA");
        Check(BaseCampRepushCore.Decide(true, true, true, true, true, false, false) == BaseCampRepushCore.kNoLot, "no current lot: skipped");
        Check(BaseCampRepushCore.Decide(true, false, true, true, false, false, true) == BaseCampRepushCore.kEa, "inactive role: EA");
        Check(BaseCampRepushCore.Decide(true, true, false, true, false, false, true) == BaseCampRepushCore.kEa, "no Sim: EA");
        // EA's tick: a trip longer than one 30-minute tick never arrives (restarted each tick); with the fix it is restarted once
        int eaStarts = 0, fixStarts = 0; bool underway = false;
        for (int tick = 0; tick < 16; tick++)
        {
            eaStarts++;
            if (BaseCampRepushCore.Decide(true, true, true, true, false, false, underway) == BaseCampRepushCore.kEa) { fixStarts++; underway = true; }
        }
        Check(eaStarts == 16 && fixStarts == 1, "one trip a night with the fix");
        Console.WriteLine(sFails == 0 ? "basecamprepush selftest: ok" : "basecamprepush selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
