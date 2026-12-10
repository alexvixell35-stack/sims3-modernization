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
        Check(FootprintEscapeCore.Step(true, 0.6f, false, false, false), "a step ending free just outside");
        Check(!FootprintEscapeCore.Step(false, 0.6f, false, false, false), "no plan");
        Check(!FootprintEscapeCore.Step(true, 0.6f, false, true, false), "ends on a Sim");
        Check(!FootprintEscapeCore.Step(true, 0.6f, false, false, true), "ends in a crib");
        Check(!FootprintEscapeCore.Step(true, 0.6f, true, false, false), "ends still inside the object's footprint");
        Check(FootprintEscapeCore.Step(true, 1.5f, false, false, false) && !FootprintEscapeCore.Step(true, 1.6f, false, false, false), "at most 1.5 m away");
        int nc = FootprintEscapeCore.kStepRadii.Length * FootprintEscapeCore.kStepDirs; float last = 0f; bool ordered = true, within = true;
        for (int i = 0; i < nc; i++) { float dx, dz; FootprintEscapeCore.StepOffset(i, out dx, out dz); float d = (float)System.Math.Sqrt(dx * dx + dz * dz);
            if (d + 0.001f < last) ordered = false; if (d > FootprintEscapeCore.kStepMaxM + 0.001f || d < 0.3f) within = false; last = d; }
        Check(ordered, "candidate spots nearest ring first");
        Check(within, "every candidate 0.3-1.5 m from the Sim");
        Check(FootprintEscapeCore.kStepPlans > 0 && FootprintEscapeCore.kStepPlans <= 8, "a few plans at most per case");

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
