using System;
using Ts3Fixes;

// Offline checks of FireLeadsCore (fireplacesim / firerubblereuse / firejobgoal, docs/2001 §6-§8).
static class FireLeadsTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        const int Ea = FireLeadsCore.Ea;
        // EA's index: reads i up to and including spots (the bug), fallback only past it
        Check(FireLeadsCore.EaSpot(0, 1) == 0, "EA: first Sim, first spot");
        Check(FireLeadsCore.EaSpot(1, 1) == 1, "EA: i == spots reads spot 1 of 1 (out of range)");
        Check(FireLeadsCore.EaSpot(2, 1) == Ea, "EA: past it, fallback");
        Check(FireLeadsCore.EaThrows(1, 1), "EA throws at i == spots");
        Check(FireLeadsCore.EaThrows(3, 3), "EA throws at i == spots (3)");
        Check(!FireLeadsCore.EaThrows(2, 3), "EA fine below spots");
        Check(!FireLeadsCore.EaThrows(4, 3), "EA fine past spots (fallback)");
        // intended index
        Check(FireLeadsCore.Spot(0, 3) == 0 && FireLeadsCore.Spot(2, 3) == 2, "below spots: its own spot");
        Check(FireLeadsCore.Spot(3, 3) == Ea, "i == spots: fallback");
        Check(FireLeadsCore.Spot(7, 3) == Ea, "past spots: fallback");
        Check(FireLeadsCore.Spot(0, 0) == Ea, "no spots: fallback");
        Check(FireLeadsCore.Spot(-1, 3) == Ea, "bad index: fallback");
        for (int n = 1; n < 6; n++) for (int i = 0; i < 9; i++)
        {
            int k = FireLeadsCore.Spot(i, n);
            Check(k == Ea || (k >= 0 && k < n), "Spot never out of range " + i + "/" + n);
        }
        // household past the list
        Check(FireLeadsCore.MovePast(false, false), "NPC past the list: moved");
        Check(!FireLeadsCore.MovePast(true, false), "household past the list: kept without hh");
        Check(FireLeadsCore.MovePast(true, true), "household past the list: moved with hh");

        // rubble
        Check(FireLeadsCore.Rubble(true, true, false) == FireLeadsCore.Act, "on, live pile: reuse");
        Check(FireLeadsCore.Rubble(false, true, false) == FireLeadsCore.Would, "off, live pile: EA (would)");
        Check(FireLeadsCore.Rubble(true, false, false) == FireLeadsCore.None, "no pile: EA makes the first");
        Check(FireLeadsCore.Rubble(false, false, false) == FireLeadsCore.None, "off, no pile: EA");
        Check(FireLeadsCore.Rubble(true, true, true) == FireLeadsCore.None, "service Sim: EA's early return");

        // goal
        Check(FireLeadsCore.Goal(true, true, true) == FireLeadsCore.Act, "on, locked goal: replan");
        Check(FireLeadsCore.Goal(false, true, true) == FireLeadsCore.Would, "off, locked goal: would");
        Check(FireLeadsCore.Goal(true, false, true) == FireLeadsCore.None, "other result: EA's");
        Check(FireLeadsCore.Goal(true, true, false) == FireLeadsCore.None, "no Sim on the route: EA's");

        // verdicts
        Check(FireLeadsCore.PlaceVerdict(false, 0) == "BROKEN" && FireLeadsCore.PlaceVerdict(false, 2) == "BROKEN", "no Panic: broken");
        Check(FireLeadsCore.PlaceVerdict(true, 1) == "FIXED", "Panic and a fallback: fixed");
        Check(FireLeadsCore.PlaceVerdict(true, 0) == "NOT-REPRODUCED", "Panic without a fallback: not reproduced");
        Check(FireLeadsCore.RubbleVerdict(2, 0) == "BROKEN" && FireLeadsCore.RubbleVerdict(2, 1) == "BROKEN", "two piles: broken");
        Check(FireLeadsCore.RubbleVerdict(1, 1) == "FIXED", "one pile, reused: fixed");
        Check(FireLeadsCore.RubbleVerdict(1, 0) == "NOT-REPRODUCED", "one pile, no reuse: not reproduced");
        Check(FireLeadsCore.RubbleVerdict(0, 0) == "NOT-REPRODUCED", "no pile: not reproduced");
        Check(FireLeadsCore.GoalVerdict(1, 0) == "BROKEN" && FireLeadsCore.GoalVerdict(3, 2) == "BROKEN", "a locked result: broken");
        Check(FireLeadsCore.GoalVerdict(0, 1) == "FIXED", "no locked result, replans: fixed");
        Check(FireLeadsCore.GoalVerdict(0, 0) == "NOT-REPRODUCED", "no locked pick at all: not reproduced");

        Console.WriteLine("fireleads selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
