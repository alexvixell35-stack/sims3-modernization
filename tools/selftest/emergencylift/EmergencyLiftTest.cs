using System;
using Ts3Fixes;

// Offline checks of EmergencyLiftCore (emergencylift / emergencylifthh, docs/713).
static class EmergencyLiftTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int Ea = EmergencyLiftCore.kEa, Would = EmergencyLiftCore.kWould, Run = EmergencyLiftCore.kRun;
        // the reported case: the player's firefighter, apartment lot, job here, EA refuses
        Check(EmergencyLiftCore.Decide(false, true, true, true, false, true) == Run, "household firefighter, hh on: ride");
        Check(EmergencyLiftCore.Decide(false, true, true, true, true, false) == Would, "household firefighter, only NPC switch on: would");
        Check(EmergencyLiftCore.Decide(false, true, true, true, false, false) == Would, "household firefighter, both off: would");
        // NPC coworker
        Check(EmergencyLiftCore.Decide(false, true, true, false, true, false) == Run, "NPC at its job lot, on: ride");
        Check(EmergencyLiftCore.Decide(false, true, true, false, false, true) == Would, "NPC, only hh on: would");
        // EA's answer stays everywhere else
        for (int m = 0; m < 64; m++)
        {
            bool ea = (m & 1) != 0, apt = (m & 2) != 0, job = (m & 4) != 0, pl = (m & 8) != 0, on = (m & 16) != 0, hh = (m & 32) != 0;
            int v = EmergencyLiftCore.Decide(ea, apt, job, pl, on, hh);
            if (ea || !apt || !job) Check(v == Ea, "EA kept: mask " + m);
            else Check(v == ((pl ? hh : on) ? Run : Would), "own switch decides: mask " + m);
            Check(v != Run || !ea, "never overrides a yes: mask " + m);
        }
        // jobdoorgreet / jobdoorgreethh: a gated lot that is the job lot, own switch decides, hh needs the base switch
        Check(EmergencyLiftCore.DecideDoor(true, true, true, true, true) == Run, "household ghost hunter, both on: past the doors");
        Check(EmergencyLiftCore.DecideDoor(true, true, true, false, true) == Would, "household, hh on without the base: would");
        Check(EmergencyLiftCore.DecideDoor(true, true, false, true, false) == Run, "NPC at its job lot, base on: past the doors");
        for (int m = 0; m < 32; m++)
        {
            bool g = (m & 1) != 0, w = (m & 2) != 0, pl = (m & 4) != 0, on = (m & 8) != 0, hh = (m & 16) != 0;
            int v = EmergencyLiftCore.DecideDoor(g, w, pl, on, hh);
            if (!g || !w) Check(v == Ea, "door: EA kept: mask " + m);
            else Check(v == (on && (!pl || hh) ? Run : Would), "door: own switch decides: mask " + m);
        }
        Console.WriteLine((sFail == 0 ? "OK" : "FAIL") + " emergencylift: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
