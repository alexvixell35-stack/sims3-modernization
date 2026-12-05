using System;
using Ts3Fixes;

// Offline checks of AlarmSib1205Core (docs/907): who alarmteardown2 acts for, which stored alarms count as stray when the
// interaction ends, and when beehivealarm removes an old handle again.
static class AlarmSib1205Test
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        Check(!AlarmSib1205Core.Acts(false, true, false), "off: never, even with the household gate on");
        Check(AlarmSib1205Core.Acts(true, false, false), "on: an NPC");
        Check(!AlarmSib1205Core.Acts(true, false, true), "on, no household gate: a household Sim is left to EA");
        Check(AlarmSib1205Core.Acts(true, true, true), "on with the household gate: a household Sim");

        // MetaRabbitHoleInteraction: visit cancelled 1 h into a 3 h wait -> 120 min left: the alarm would end a later action
        Check(AlarmSib1205Core.Stray(true, 120f), "visit ended early: pending alarm removed");
        // the wait ran out: TimerFinished fired, the manager no longer knows the handle (GetTimeLeft 0)
        Check(!AlarmSib1205Core.Stray(true, 0f), "alarm fired already: nothing to remove");
        Check(!AlarmSib1205Core.Stray(false, 0f), "alarm never armed (route into the building failed): nothing");
        Check(!AlarmSib1205Core.Stray(false, 30f), "invalid handle: nothing, whatever the time");
        // sprinkler: reset in DoLoop, the self re-arming jump alarm has a few minutes left
        Check(AlarmSib1205Core.Stray(true, 3.5f), "sprinkler reset: the re-arming jump alarm removed");

        // beehivealarm: BeekeepingBox full -> EA clears the field after its Global remove (missed the lot manager)
        Check(AlarmSib1205Core.Rearmed(true, true), "honey alarm cleared by EA: old handle removed in the lot manager");
        Check(!AlarmSib1205Core.Rearmed(true, false), "field unchanged (store not full): nothing");
        Check(!AlarmSib1205Core.Rearmed(false, true), "no old handle (first show end, timers never started): nothing");

        Console.WriteLine("alarmsib1205: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
