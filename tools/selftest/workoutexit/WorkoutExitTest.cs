using System;
using Ts3Fixes;

// Offline self-check of WorkoutExitCore (workoutexit / workoutexithh): bench animation switches bounded in real time.
static class WorkoutExitTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL: " + what); } }

    static void Main()
    {
        Check(WorkoutExitCore.MinMs(10f) == 9000, "EA's 10 sim-min: 9 s floor");
        Check(WorkoutExitCore.MinMs(0f) == 9000 && WorkoutExitCore.MinMs(float.NaN) == 9000 && WorkoutExitCore.MinMs(1e9f) == 9000, "bad interval: EA's 10");

        int go = HhSharedCore.Scope(true, true, false, true, false);
        int would = HhSharedCore.Scope(true, true, false, false, false);
        int exempt = HhSharedCore.Scope(true, true, true, true, false);
        Check(go == HhSharedCore.kGo && would == HhSharedCore.kWould && exempt == HhSharedCore.kExempt, "scopes");
        Check(HhSharedCore.Scope(true, true, true, false, true) == HhSharedCore.kGo, "hh switch: household goes");

        WorkoutExitCore c = new WorkoutExitCore();
        object m1 = new object(), m2 = new object();
        Check(c.Switch(1, m1, 1000, 9000, go) == WorkoutExitCore.kRun, "first switch runs");
        Check(c.Switch(1, m1, 1400, 9000, go) == WorkoutExitCore.kSkip, "0.4 s later (speed 3): skipped");
        Check(c.Switch(1, m1, 9999, 9000, go) == WorkoutExitCore.kSkip, "the floor runs from the last switch made");
        Check(c.Switch(1, m1, 10000, 9000, go) == WorkoutExitCore.kRun, "9 s after the last switch made: runs");
        Check(c.Switch(1, m1, 20000, 9000, go) == WorkoutExitCore.kRun, "normal speed (10 s apart): always runs");
        Check(c.Switch(1, m2, 20001, 9000, go) == WorkoutExitCore.kRun, "a new workout's state machine starts over");
        Check(c.Switch(2, m1, 20002, 9000, go) == WorkoutExitCore.kRun, "another Sim: own record");
        Check(c.Switch(0, m1, 0, 9000, go) == WorkoutExitCore.kRun && c.Switch(3, null, 0, 9000, go) == WorkoutExitCore.kRun
            && c.Switch(1, m2, 20002, 0, go) == WorkoutExitCore.kRun, "no Sim, no machine, no floor: runs");

        // off and exempt: counted, EA's request made
        WorkoutExitCore o = new WorkoutExitCore();
        o.Switch(1, m1, 0, 9000, would);
        Check(o.Switch(1, m1, 400, 9000, would) == WorkoutExitCore.kWould, "off: would");
        Check(o.Switch(1, m1, 800, 9000, exempt) == WorkoutExitCore.kExempt, "household without hh: exempt");
        Check(o.Switch(1, m1, 9500, 9000, go) == WorkoutExitCore.kSkip, "would / exempt requests were made: the floor runs from them");

        // tick wrap
        WorkoutExitCore w = new WorkoutExitCore();
        w.Switch(1, m1, int.MaxValue - 100, 9000, go);
        Check(w.Switch(1, m1, int.MinValue + 100, 9000, go) == WorkoutExitCore.kSkip, "tick wrap: 201 ms later skipped");
        Check(w.Switch(1, m1, int.MinValue + 9000, 9000, go) == WorkoutExitCore.kRun, "tick wrap: past the floor runs");

        // bounded
        WorkoutExitCore b = new WorkoutExitCore();
        for (ulong i = 1; i <= 2000; i++) b.Switch(i, m1, 0, 9000, go);
        Check(b.Count <= WorkoutExitCore.kMax, "table bounded (" + b.Count + ")");
        GC.KeepAlive(m1); GC.KeepAlive(m2);

        if (sFails == 0) Console.WriteLine("workoutexit selftest: OK");
        else { Console.WriteLine("workoutexit selftest: " + sFails + " FAILED"); Environment.Exit(1); }
    }
}
