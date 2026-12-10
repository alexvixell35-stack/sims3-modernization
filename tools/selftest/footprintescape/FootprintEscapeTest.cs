using System;
using Ts3Fixes;

// Offline checks of FootprintEscapeCore (footprintescape / footprintescapehh, docs/660 §7).
static class FootprintEscapeTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int None = FootprintEscapeCore.kNone, Would = FootprintEscapeCore.kWould, Exempt = FootprintEscapeCore.kExempt, Go = FootprintEscapeCore.kGo;

        // scope: hh only with the base switch
        Check(FootprintEscapeCore.Scope(false, false, true, true) == None, "not the case");
        Check(FootprintEscapeCore.Scope(true, false, false, false) == Would, "NPC, both off: would");
        Check(FootprintEscapeCore.Scope(true, false, false, true) == Would, "NPC, hh alone: would");
        Check(FootprintEscapeCore.Scope(true, true, false, true) == Would, "household, hh alone: would (needs the base)");
        Check(FootprintEscapeCore.Scope(true, false, true, false) == Go, "NPC, base on");
        Check(FootprintEscapeCore.Scope(true, true, true, false) == Exempt, "household, base only: exempt");
        Check(FootprintEscapeCore.Scope(true, true, true, true) == Go, "household, both on");

        // the case needs every part
        Check(FootprintEscapeCore.Kind(true, true, true, true), "no path, object, live owner, inside");
        Check(!FootprintEscapeCore.Kind(false, true, true, true), "another failure");
        Check(!FootprintEscapeCore.Kind(true, false, true, true), "a wall or Sim blocker");
        Check(!FootprintEscapeCore.Kind(true, true, false, true), "no live owner (ghostfootprint's case)");
        Check(!FootprintEscapeCore.Kind(true, true, true, false), "the Sim stands outside the footprint");

        // what may be ignored
        Check(FootprintEscapeCore.Ignorable(false, false, false, true, false), "a counter or platform");
        Check(!FootprintEscapeCore.Ignorable(true, false, false, true, false), "never a Sim");
        Check(!FootprintEscapeCore.Ignorable(false, true, false, true, false), "never a door, stairs or ladder");
        Check(!FootprintEscapeCore.Ignorable(false, false, true, true, false), "never a crib");
        Check(!FootprintEscapeCore.Ignorable(false, false, false, false, false), "never an object out of the world");
        Check(!FootprintEscapeCore.Ignorable(false, false, false, true, true), "never the target");

        // the walk
        Check(FootprintEscapeCore.Walk(true, false, false), "a plan ending free");
        Check(!FootprintEscapeCore.Walk(false, false, false), "no plan");
        Check(!FootprintEscapeCore.Walk(true, true, false), "ends on a Sim");
        Check(!FootprintEscapeCore.Walk(true, false, true), "ends in a crib");

        // cooling, with tick wrap
        int k = FootprintEscapeCore.kCoolMs;
        Check(!FootprintEscapeCore.Cooling(false, 100, 100), "never tried");
        Check(FootprintEscapeCore.Cooling(true, 100 + k - 1, 100), "inside the cooldown");
        Check(!FootprintEscapeCore.Cooling(true, 100 + k, 100), "cooldown over");
        Check(FootprintEscapeCore.Cooling(true, int.MinValue + 10, int.MaxValue - 10), "tick count wrapped");
        Check(!FootprintEscapeCore.Cooling(true, 0, 1000), "a clock going back is not cooling");

        Console.WriteLine("footprintescape selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
