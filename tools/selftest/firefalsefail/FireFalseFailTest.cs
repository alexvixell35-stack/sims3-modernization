using System;
using Ts3Fixes;

// Offline self-check of FireFalseFailCore (docs/982), with a small model of EA's fail count to show what the rules change.
static class FireFalseFailTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    // EA's count: each failure handled by EA's body adds 1; at 6 the firefighters leave.
    static int Count(bool on, bool[] current, bool[] gone)
    {
        int n = 0;
        for (int i = 0; i < current.Length; i++)
            if (FireFalseFailCore.Decide(on, true, current[i], gone[i]) == FireFalseFailCore.kEa) n++;
        return n;
    }

    static void Main()
    {
        // Decide: on, yielding, current state, target gone
        Check(FireFalseFailCore.Decide(true, true, true, true) == FireFalseFailCore.kAdvance, "target gone: next target");
        Check(FireFalseFailCore.Decide(true, true, false, true) == FireFalseFailCore.kStale, "stale state, target gone: no state change");
        Check(FireFalseFailCore.Decide(true, true, false, false) == FireFalseFailCore.kStale, "stale state, target there: no state change");
        Check(FireFalseFailCore.Decide(true, true, true, false) == FireFalseFailCore.kEa, "control: a real failure runs EA's body");
        Check(FireFalseFailCore.Decide(true, false, true, true) == FireFalseFailCore.kEa, "control: no yielding context, EA's body (which returns)");
        Check(FireFalseFailCore.Decide(false, true, false, true) == FireFalseFailCore.kEa, "control: switch off");
        Check(FireFalseFailCore.FireGone(false, false) && FireFalseFailCore.FireGone(true, true) && !FireFalseFailCore.FireGone(true, false), "fire gone = none or destroyed");
        Check(FireFalseFailCore.SimGone(false, false, false) && FireFalseFailCore.SimGone(true, true, true) && FireFalseFailCore.SimGone(true, false, false)
            && !FireFalseFailCore.SimGone(true, false, true), "Sim gone = none, deleted or no longer on fire");
        Check(FireFalseFailCore.BackToBurning(true, false, true) && !FireFalseFailCore.BackToBurning(true, false, false)
            && !FireFalseFailCore.BackToBurning(true, true, true) && !FireFalseFailCore.BackToBurning(false, false, false), "burning list only for a Sim that still burns");
        // Six failures in one visit: three tiles put out by the household, two stale callbacks, one tile behind a wall.
        bool[] current = { true, true, true, false, false, true };
        bool[] gone = { true, true, true, false, false, false };
        Check(Count(false, current, gone) == 6, "EA: all six count, the firefighters leave");
        Check(Count(true, current, gone) == 1, "on: only the real reach failure counts");
        // Six real reach failures still end the visit.
        bool[] c6 = { true, true, true, true, true, true };
        bool[] g6 = { false, false, false, false, false, false };
        Check(Count(true, c6, g6) == 6, "on: six real failures still count to EA's limit");

        if (sFails > 0) { Console.WriteLine("firefalsefail selftest: " + sFails + " FAIL"); Environment.Exit(1); }
        Console.WriteLine("firefalsefail selftest: ok");
    }
}
