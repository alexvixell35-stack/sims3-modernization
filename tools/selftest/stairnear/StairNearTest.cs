using System;
using Ts3Fixes;

// Offline checks of StairNearCore (stairadj, stairobjpass, stairreset; docs/876).
static class StairNearTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int N = StairNearCore.kNone, W = StairNearCore.kWould, X = StairNearCore.kExempt, G = StairNearCore.kGo;
        // scope: base switch for NPCs, hh switch only with the base switch
        Check(StairNearCore.ArmResetWatch(true) && !StairNearCore.ArmResetWatch(false), "stairreset watch alarm only with stairreset on (#955)");
        Check(StairNearCore.Decide(false, true, false, true, true) == N, "no case: none");
        Check(StairNearCore.Decide(true, true, false, false, false) == W, "NPC, all off: would");
        Check(StairNearCore.Decide(true, true, false, false, true) == W, "NPC, only hh on (the default): would");
        Check(StairNearCore.Decide(true, true, true, false, true) == W, "household, only hh on: would (hh acts only with the base)");
        Check(StairNearCore.Decide(true, true, false, true, false) == G, "NPC, base on: go");
        Check(StairNearCore.Decide(true, true, true, true, false) == X, "household, base on, hh off: exempt");
        Check(StairNearCore.Decide(true, true, true, true, true) == G, "household, both on: go");
        Check(StairNearCore.Decide(true, false, false, true, true) == X, "pet for stairadj: exempt");

        // near: flat reach and same level
        Check(StairNearCore.EndNear(1.4f, 0.2f, StairNearCore.kReach), "1.4 m, same level: near");
        Check(StairNearCore.EndNear(StairNearCore.kReach, 0f, StairNearCore.kReach), "exactly at the reach: near");
        Check(!StairNearCore.EndNear(1.6f, 0f, StairNearCore.kReach), "1.6 m: not near");
        Check(!StairNearCore.EndNear(0.5f, -3f, StairNearCore.kReach), "one level down: not near");
        Check(!StairNearCore.EndNear(0.5f, 1.0f, StairNearCore.kReach), "1 m height: other level");

        // stairadj case: never through a lock, never for a Sim blocker, not twice
        Check(StairNearCore.AdjCase(true, 1, false, false, false, false), "failed plan by a landing: case");
        Check(!StairNearCore.AdjCase(false, 1, false, false, false, false), "succeeded: no case");
        Check(!StairNearCore.AdjCase(true, 0, false, false, false, false), "no stairs near: no case");
        Check(!StairNearCore.AdjCase(true, 1, true, false, false, false), "option already set: no case");
        Check(!StairNearCore.AdjCase(true, 1, false, true, false, false), "destination portal locked: kept");
        Check(!StairNearCore.AdjCase(true, 1, false, false, true, false), "room locked against the Sim: kept");
        Check(!StairNearCore.AdjCase(true, 1, false, false, false, true), "Sim blocker: kept");

        // stairobjpass: straight stairs only, not hidden, Sims that may walk stairs
        Check(StairNearCore.PassCase(true, true, false, true), "blocked straight stairs: pass");
        Check(!StairNearCore.PassCase(false, true, false, true), "EA not blocked: nothing");
        Check(!StairNearCore.PassCase(true, false, false, true), "door / other portal: EA");
        Check(!StairNearCore.PassCase(true, true, true, true), "hidden stairs: EA");
        Check(!StairNearCore.PassCase(true, true, false, false), "toddler / puppy / kitten: EA");

        // stairreset: wait ends only when asleep and the stairs are gone or hidden, after the grace ticks
        Check(StairNearCore.GoneEnd(true, true, false), "asleep, stairs gone: end");
        Check(StairNearCore.GoneEnd(true, false, true), "asleep, stairs hidden: end");
        Check(!StairNearCore.GoneEnd(true, false, false), "asleep, stairs there: EA wait");
        Check(!StairNearCore.GoneEnd(false, true, false), "woken already: nothing");
        Check(StairNearCore.GoneTicks(true) == 2 && StairNearCore.GoneTicks(false) == 10, "grace: 2 ticks gone, 10 hidden");
        Check(StairNearCore.CameraOff(true, false), "active Sim, walk left by a reset: camera off");
        Check(!StairNearCore.CameraOff(true, true), "normal return: EA already turned it off");
        Check(!StairNearCore.CameraOff(false, false), "not the active Sim: camera untouched");

        Console.WriteLine("stairnear selftest: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
