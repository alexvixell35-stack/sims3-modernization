using System;
using Ts3Fixes;

// Offline checks of StairStopCore (stairstop, docs/697).
static class StairStopTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        Check(StairStopCore.Decide(true, true, true, true, 1, 0) == StairStopCore.kGo, "one Sim at the lane start: walk on");
        Check(StairStopCore.Decide(true, true, true, true, 3, 0) == StairStopCore.kGo, "a crowd of Sims at the lane: walk on");
        Check(StairStopCore.Decide(true, true, true, true, 1, 1) == StairStopCore.kKeptObject, "an object in the way too: EA's wait");
        Check(StairStopCore.Decide(true, true, true, true, 0, 2) == StairStopCore.kNone, "objects only: not this rule");
        Check(StairStopCore.Decide(true, true, true, false, 1, 0) == StairStopCore.kKeptFar, "far from any lane: ordinary walk, EA's wait (simpass grace)");
        Check(StairStopCore.Decide(false, true, true, true, 1, 0) == StairStopCore.kWould, "off: would");
        Check(StairStopCore.Decide(true, false, true, true, 1, 0) == StairStopCore.kExempt, "household without stairstophh: exempt");
        Check(StairStopCore.Decide(false, false, true, true, 1, 0) == StairStopCore.kWould, "off counts would before scope");
        Check(StairStopCore.Decide(true, true, false, true, 1, 0) == StairStopCore.kNone, "not a stair approach (animation begun or other portal): never");
        Check(StairStopCore.Decide(true, true, true, false, 1, 1) == StairStopCore.kKeptObject, "object beats far");
        Check(StairStopCore.Decide(false, true, true, false, 1, 0) == StairStopCore.kKeptFar, "far beats off");
        Check(StairStopCore.Decide(true, false, true, false, 1, 0) == StairStopCore.kKeptFar, "far beats exempt");
        Check(StairStopCore.Decide(false, true, true, true, 1, 1) == StairStopCore.kKeptObject, "object beats off");
        Check(StairStopCore.KillerName(StairStopCore.kKills) == "?" && StairStopCore.KillerName(-1) == "?", "kill name out of range");
        Check(StairStopCore.Killer("ObstacleEncounteredRouteInterruptAction") == StairStopCore.kKillObstacle, "obstacle wait");
        Check(StairStopCore.Killer("ChangeDestinationRouteInterruptAction") == StairStopCore.kKillChangeDest, "change destination");
        Check(StairStopCore.Killer("ReplanRouteInterruptAction") == StairStopCore.kKillReplan, "replan (ForceReplan)");
        Check(StairStopCore.Killer("RouteInterruptAction") == StairStopCore.kKillOther, "callback interrupt: other");
        Check(StairStopCore.Killer(null) == StairStopCore.kKillNone, "nothing after the portal action");
        for (int k = 0; k < StairStopCore.kKills; k++) Check(StairStopCore.KillerName(k) != "?", "name for kill kind " + k);
        Console.WriteLine("stairstop selftest: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
