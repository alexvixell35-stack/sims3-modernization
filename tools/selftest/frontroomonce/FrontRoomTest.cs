using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of FrontRoomCore (frontroomonce, docs/737).
static class FrontRoomTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static Dictionary<int, int[]> sG;
    static Dictionary<int, uint> sS;
    static uint Size(int r) { uint v; return sS.TryGetValue(r, out v) ? v : 10u; }
    static int[] Links(int r) { int[] v; return sG.TryGetValue(r, out v) ? v : new int[0]; }

    static void Walk(bool once, uint cap, out uint t, out uint f, out int n, out int w)
    {
        FrontRoomCore.Walk(1, Size, Links, cap, once, 1000, out t, out f, out n, out w);
    }

    static int Main()
    {
        uint t, f; int n, w;
        // a triangle: door room 1 links 2 and 3, 2 and 3 link each other
        sS = new Dictionary<int, uint>();
        sG = new Dictionary<int, int[]>();
        sG[1] = new int[] { 2, 3 }; sG[2] = new int[] { 1, 3 }; sG[3] = new int[] { 1, 2 };
        Walk(false, 600, out t, out f, out n, out w);
        Check(t == 40 && n == 3 && w == 1 && f == 10, "game order: room 2 pushed twice, summed twice, counted twice");
        Walk(true, 600, out t, out f, out n, out w);
        Check(t == 30 && n == 2 && w == 0 && f == 10, "once: each room once");
        // a chain has no second path: both walks agree
        sG = new Dictionary<int, int[]>();
        sG[1] = new int[] { 2 }; sG[2] = new int[] { 1, 3 }; sG[3] = new int[] { 2 };
        uint t2, f2; int n2, w2;
        Walk(false, 600, out t, out f, out n, out w);
        Walk(true, 600, out t2, out f2, out n2, out w2);
        Check(t == t2 && n == n2 && w == 0, "chain: the same either way");
        // outside and room 0 are never pushed
        sG = new Dictionary<int, int[]>();
        sG[1] = new int[] { FrontRoomCore.kOutside, 0, 2 };
        Walk(true, 600, out t, out f, out n, out w);
        Check(t == 20 && n == 1, "outside and room 0 skipped");
        // the cap stops the walk
        sG = new Dictionary<int, int[]>();
        sG[1] = new int[] { 2, 3, 4 };
        Walk(true, 15, out t, out f, out n, out w);
        Check(t == 20 && n == 3, "cap reached after the second room: rooms pushed still count");
        // a self-link cycle cannot loop forever with the step bound
        sG = new Dictionary<int, int[]>();
        sG[1] = new int[] { 1 };
        Walk(false, 600, out t, out f, out n, out w);
        Check(t == 10 && n == 0, "a room linked to itself: in the table after its pop, not pushed");
        // Score: the game's formula with its default tunables
        float s1 = FrontRoomCore.Score(150 * 4, 150, 3, 64, 0, 1f, 1f, 1f, 150f, 600, 3f, 0.75f);
        Check(Math.Abs(s1 + 0.75f) < 1e-4f, "full marks: -suitability");
        float s2 = FrontRoomCore.Score(40, 40, 0, 64, 0, 1f, 1f, 1f, 150f, 600, 3f, 0.75f);
        Check(s2 == float.MaxValue, "below the minimum quadrants: not a front room");
        float s3 = FrontRoomCore.Score(80, 40, 1, 64, 0, 1f, 1f, 1f, 150f, 600, 3f, 0.75f), s4 = FrontRoomCore.Score(120, 40, 2, 64, 0, 1f, 1f, 1f, 150f, 600, 3f, 0.75f);
        Check(s4 < s3, "an inflated walk scores better (the bug's effect)");
        Check(FrontRoomCore.Score(10, 10, 0, 64, 0, 0f, 0f, 0f, 150f, 600, 3f, 0.75f) == 0f, "all weights zero: 0 as the game");
        // Decide
        Check(FrontRoomCore.Decide(false, true, false) == FrontRoomCore.kWould, "off: compare");
        Check(FrontRoomCore.Decide(true, false, true) == FrontRoomCore.kExempt, "household lot without the hh switch");
        Check(FrontRoomCore.Decide(true, true, true) == FrontRoomCore.kGo && FrontRoomCore.Decide(true, false, false) == FrontRoomCore.kGo, "on");

        Console.WriteLine("frontroomonce selftest: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
