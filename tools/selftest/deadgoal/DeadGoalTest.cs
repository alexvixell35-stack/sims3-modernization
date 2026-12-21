using System;
using Ts3Fixes;

// Offline checks of DeadGoalCore (deadgoal's memo, DeadGoal.cs).
static class DeadGoalTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        object o; int ms; bool any;
        Check(!DeadGoalCore.Worth(false, 5, 500) && !DeadGoalCore.Worth(true, 0, 500) && !DeadGoalCore.Worth(true, 5, 99) && DeadGoalCore.Worth(true, 5, 100),
            "worth: an empty path to a real lot that cost 100 ms or more");
        DeadGoalCore m = new DeadGoalCore();
        m.Remember(7, 1, 3, 9, 1000, 1900, "r");
        Check(m.Answer(7, 1, 3, 9, 2000, out o, out ms, out any) && !any && ms == 1900 && (string)o == "r", "same start, same options and flags: answered");
        Check(!m.Answer(7, 2, 3, 9, 2000, out o, out ms, out any), "another start: planned again");
        Check(!m.Answer(7, 1, 4, 9, 2000, out o, out ms, out any) && !m.Answer(7, 1, 3, 8, 2000, out o, out ms, out any), "other options or age/species: planned again");
        Check(!m.Answer(8, 1, 3, 9, 2000, out o, out ms, out any), "another goal: planned again");
        Check(!m.Answer(7, 1, 3, 9, 1000 + DeadGoalCore.kWindowMs, out o, out ms, out any), "window over: planned again");
        // whole-lot goal: one failed spot (a fenced front door) is not an unreachable lot; a second, different spot is
        m.Remember(70, 1, 3, 9, 1000, 300, "l", 501);
        m.Remember(70, 1, 3, 9, 1100, 300, "l", 501);
        Check(!m.Answer(70, 1, 3, 9, 2000, out o, out ms, out any), "whole lot, one cell failed (twice): planned again");
        m.Remember(70, 1, 3, 9, 1200, 300, "l", 502);
        Check(m.Answer(70, 1, 3, 9, 2000, out o, out ms, out any) && !any, "whole lot, two cells failed: answered");
        Check(!m.Answer(7, 1, 3, 9, 500, out o, out ms, out any), "a clock before the entry is not fresh");
        m.Remember(7, 2, 3, 9, 3000, 800, "r2");
        Check(!m.Answer(7, 5, 3, 9, 4000, out o, out ms, out any), "two starts failed: a third start still plans");
        m.Remember(7, 3, 3, 9, 3500, 800, "r3");
        Check(m.Answer(7, 5, 3, 9, 4000, out o, out ms, out any) && any, "three starts failed: any start is answered");
        Check(!m.Answer(7, 5, 3, 9, 1000 + DeadGoalCore.kWindowMs + 1, out o, out ms, out any), "the first start went stale: two fresh starts again, a new start plans");
        for (int i = 0; i < 10; i++) m.Remember(7, (ulong)(10 + i), 3, 9, 5000 + i, 100, "x");
        Check(m.Answer(7, 19, 3, 9, 6000, out o, out ms, out any) && !any, "starts kept to kMaxStarts, the newest stays");
        for (int g = 0; g < DeadGoalCore.kMaxGoals + 5; g++) m.Remember((ulong)(100 + g), 1, 3, 9, 7000, 200, "g");
        Check(m.Count <= DeadGoalCore.kMaxGoals, "goals bounded");
        Console.WriteLine((sFail == 0 ? "OK" : "FAILED") + " deadgoal selftest: " + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
