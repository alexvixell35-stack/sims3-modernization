using System;
using Ts3Fixes;

// Offline checks of CribWaitCore (cribwait, docs/703).
static class CribWaitTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Decide(noDest, noPath, blockerIsHeld, held, tried, fixOn, inScope)
        Check(CribWaitCore.Decide(true, false, false, 1, false, true, true) == CribWaitCore.kTry, "no destination, a baby in the crib: plan without it (s2691 Collins crib)");
        Check(CribWaitCore.Decide(false, true, true, 1, false, true, true) == CribWaitCore.kTry, "no path, the held child is the blocker: plan without it");
        Check(CribWaitCore.Decide(false, true, false, 1, false, true, true) == CribWaitCore.kKeep, "no path, another blocker (a parent at the slot): the game's wait");
        Check(CribWaitCore.Decide(false, false, false, 1, false, true, true) == CribWaitCore.kKeep, "other failure (locked portal): the game's wait");
        Check(CribWaitCore.Decide(true, false, false, 0, false, true, true) == CribWaitCore.kKeep, "nobody held in the destination: the game's wait");
        Check(CribWaitCore.Decide(true, false, false, 1, true, true, true) == CribWaitCore.kKeep, "tried once this wait: no second plan");
        Check(CribWaitCore.Decide(true, false, false, 1, false, false, true) == CribWaitCore.kWould, "off: would");
        Check(CribWaitCore.Decide(true, false, false, 1, false, true, false) == CribWaitCore.kExempt, "household without cribwaithh: exempt");
        // crib race: EmptyCrib(isHold, cribHasChild, fixOn, inScope)
        Check(CribWaitCore.EmptyCrib(true, false, true, true) == CribWaitCore.kEnd, "Hold walk, another Sim took the child: the walk ends (EA's Hold exits at the slot)");
        Check(CribWaitCore.EmptyCrib(true, true, true, true) == CribWaitCore.kKeep, "child still in the crib: the game's wait");
        Check(CribWaitCore.EmptyCrib(false, false, true, true) == CribWaitCore.kKeep, "not a Hold (putting a child in an empty crib): the game's wait");
        Check(CribWaitCore.EmptyCrib(true, false, false, true) == CribWaitCore.kWould, "off: would");
        Check(CribWaitCore.EmptyCrib(true, false, true, false) == CribWaitCore.kExempt, "household without cribwaithh: exempt");
        Check(CribWaitCore.Held(true, false, true, false), "baby in the crib, posture does not route: held");
        Check(!CribWaitCore.Held(true, true, true, false), "toddler standing (routes): not held");
        Check(!CribWaitCore.Held(false, false, true, false), "baby in another object: not held");
        Check(!CribWaitCore.Held(true, false, false, false), "adult sitting in the destination: not held");
        Check(!CribWaitCore.Held(true, false, true, true), "the waiter itself: not held");
        Console.WriteLine((sFail == 0 ? "ok" : "FAIL") + ": cribwait " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
