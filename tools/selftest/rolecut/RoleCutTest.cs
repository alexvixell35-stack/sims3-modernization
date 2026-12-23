using System;
using Ts3Fixes;

// Offline self-check of RoleCutMemo (docs/12130).
static class RoleCutTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const long H6 = 1000;
        RoleCutMemo m = new RoleCutMemo(H6);
        Check(!m.Take(1, 7, 0, 0), "no cut: no longer limit");
        Check(m.Cut(1, 7, 100, 5000), "cut remembered");
        Check(!m.Take(1, 7, 100, 5087), "a second plan right behind the cut does not use it up");
        Check(!m.Take(1, 8, 140, 9000), "another lot does not use it up");
        Check(!m.Take(2, 7, 140, 9000), "another Sim does not get it");
        Check(m.Take(1, 7, 140, 6500), "next try to the workplace gets it");
        Check(!m.Take(1, 7, 150, 9000), "once per cut");
        Check(!m.Cut(1, 7, 200, 10000), "cut again inside the window: not remembered as usable");
        Check(!m.Take(1, 7, 240, 20000), "once per window");
        m.Cut(1, 7, 1139, 30000);
        Check(!m.Take(1, 7, 1139, 40000), "last tick of the window");
        Check(m.Take(1, 7, 1140, 40000), "window over: again");
        m.Cut(3, 7, 100, 0);
        Check(!m.Take(3, 7, 1100, 90000), "a cut older than the window is forgotten");
        m.Cut(4, 7, 500, 0);
        Check(!m.Take(4, 7, 400, 90000), "clock went back: forgotten");
        m.Cut(5, 7, 100, int.MaxValue - 100);
        Check(m.Take(5, 7, 110, unchecked(int.MaxValue + 2000)), "wall clock wraps");
        m.Clear();
        for (ulong i = 0; i < RoleCutMemo.kMaxSims; i++) m.Cut(100 + i, 7, 0, 0);
        Check(!m.Cut(1, 7, 10, 0) && m.Count == RoleCutMemo.kMaxSims, "full: nobody pushed out inside the window");
        Check(m.Cut(1, 7, 5000, 0) && m.Count == 1, "full of old ones: dropped");
        Console.WriteLine(sFails == 0 ? "rolecut selftest: ok" : "rolecut selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
