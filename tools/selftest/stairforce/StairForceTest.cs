using System;
using System.Collections.Generic;
using Ts3Agent;

// Offline checks of StairForceCore (stair_force press tiles, candidates, dig area). Fixture: the 2026-12-05 runs' ref flight,
// bottom tile 13,6 L0, top 8,6 L1, facing 180, run 4.83 m (5 tiles).
static class StairForceTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Eq(int[] a, int x, int z) { return a[0] == x && a[1] == z; }

    static int Main()
    {
        Check(Eq(StairForceCore.Step(0), 1, 0) && Eq(StairForceCore.Step(90), 0, 1) && Eq(StairForceCore.Step(180), -1, 0) && Eq(StairForceCore.Step(270), 0, -1), "steps");
        Check(Eq(StairForceCore.Step(-90), 0, -1) && Eq(StairForceCore.Step(450), 0, 1), "steps wrap");
        // mode press tiles from ref 13,6 facing 180, 5-tile run
        Check(Eq(StairForceCore.ModeTile("under", 13, 6, 180, 5, 0), 13, 6), "under shift 0: ref's press");
        Check(Eq(StairForceCore.ModeTile("under", 13, 6, 180, 5, 1), 12, 6), "under shift 1: one tile up ref's ascent");
        Check(Eq(StairForceCore.ModeTile("inline", 13, 6, 180, 5, 0), 19, 6), "inline: top one tile before ref's bottom");
        Check(Eq(StairForceCore.ModeTile("switchback", 13, 6, 180, 5, 0), 8, 5), "switchback: reversed, beside");
        Check(Eq(StairForceCore.ModeTile(null, 13, 6, 180, 5, 0), 13, 6), "no mode: ref's press");
        // candidates: first the wanted tile, nearest first, bounded, inside the lot
        List<int[]> c = StairForceCore.Candidates(13, 6, 180, 5, 30, 20, null, 9);
        Check(c.Count == 9 && Eq(c[0], 13, 6) && Eq(c[1], 14, 6), "candidates: wanted tile first, 9 max");
        Check(StairForceCore.Candidates(13, 6, 180, 5, 30, 20, null, 0).Count == 1, "candidates: at least one asked");
        // a run that would leave the lot is dropped: press 3,6 facing 180 ends at -2
        foreach (int[] t in StairForceCore.Candidates(3, 6, 180, 5, 30, 20, null, 13))
            Check(t[0] - 5 >= 1, "candidates: run inside the lot (" + t[0] + "," + t[1] + ")");
        // basement: inside the dug area 5,3 - 16,9 (s2587's dig): under at 13,6 fits, inline at 19,6 does not
        int[] dug = { 5, 3, 16, 9 };
        Check(StairForceCore.Candidates(13, 6, 180, 5, 30, 20, dug, 9).Count > 0 && Eq(StairForceCore.Candidates(13, 6, 180, 5, 30, 20, dug, 9)[0], 13, 6), "under in the dug area");
        Check(StairForceCore.Candidates(19, 6, 180, 5, 30, 20, dug, 9).Count == 0, "inline outside margin-3 dig: no candidate (dig ahead needed)");
        // dig ahead 7 beyond the bottom end (facing 180: +x) makes room for the inline flight
        int[] r = StairForceCore.DigRect(13, 6, 8, 6, 180, 3, 7, 30, 20);
        Check(r[0] == 5 && r[1] == 3 && r[2] == 23 && r[3] == 9, "dig rect ahead: " + string.Join(",", Array.ConvertAll(r, i => i.ToString())));
        Check(StairForceCore.Candidates(19, 6, 180, 5, 30, 20, r, 9).Count > 0, "inline inside the dig with ahead");
        int[] cl = StairForceCore.DigRect(13, 6, 8, 6, 180, 3, 20, 25, 8);
        Check(cl[0] >= 1 && cl[1] >= 1 && cl[2] <= 23 && cl[3] <= 6, "dig rect clamped to the lot");
        Console.WriteLine("stairforce self-check: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
