using System;
using System.Collections.Generic;

namespace Ts3Agent
{
    // Game-independent rules of stair_force placement (Handlers/StairForceHandlers.cs); offline check
    // tools/selftest/stairforce (node tools/selftest/stairforce/run.ts).
    public static class StairForceCore
    {
        // lot-frame unit step of a facing (0 = +x, 90 = +z, 180 = -x, 270 = -z)
        public static int[] Step(int facing)
        {
            switch (((facing % 360) + 360) % 360)
            {
                case 0: return new int[] { 1, 0 };
                case 90: return new int[] { 0, 1 };
                case 180: return new int[] { -1, 0 };
                default: return new int[] { 0, -1 };
            }
        }

        // First press tile for a mode, from ref's press (bottom) tile, ref's facing and its run in whole tiles. The press tile is
        // the new flight's bottom tile; the anchor check after a placement still moves it by the remaining error.
        //   under:      same facing, run centre `shift` tiles along ref's ascent -> ref's press + shift * f
        //   inline:     same facing, top 1 tile before ref's bottom -> ref's press - (run + 1) * f
        //   switchback: reversed facing, top 1 tile to the side of ref's bottom -> ref's press + run * f + side
        public static int[] ModeTile(string mode, int refX, int refZ, int refFacing, int runTiles, int shift)
        {
            int[] f = Step(refFacing), s = Step(refFacing + 90);
            if (mode == "under") return new int[] { refX + shift * f[0], refZ + shift * f[1] };
            if (mode == "inline") return new int[] { refX - (runTiles + 1) * f[0], refZ - (runTiles + 1) * f[1] };
            if (mode == "switchback") return new int[] { refX + runTiles * f[0] + s[0], refZ + runTiles * f[1] + s[1] };
            return new int[] { refX, refZ };
        }

        static readonly int[][] kRing = {
            new int[] { 0, 0 }, new int[] { 1, 0 }, new int[] { -1, 0 }, new int[] { 0, 1 }, new int[] { 0, -1 },
            new int[] { 1, 1 }, new int[] { -1, -1 }, new int[] { 1, -1 }, new int[] { -1, 1 },
            new int[] { 2, 0 }, new int[] { -2, 0 }, new int[] { 0, 2 }, new int[] { 0, -2 } };

        // Press tiles to try, nearest first: the wanted tile, then the ring round it; only tiles whose whole run (press tile to
        // press + runTiles along the facing) lies inside the lot's inner tiles (1 .. size-2) and, when `area` is given
        // (x0, z0, x1, z1: a dug basement), inside it. At most max (>= 1) tiles; empty when none fits.
        public static List<int[]> Candidates(int x, int z, int facing, int runTiles, int lotW, int lotD, int[] area, int max)
        {
            List<int[]> res = new List<int[]>();
            int[] f = Step(facing);
            foreach (int[] o in kRing)
            {
                if (res.Count >= Math.Max(1, max)) break;
                int px = x + o[0], pz = z + o[1], ex = px + runTiles * f[0], ez = pz + runTiles * f[1];
                if (!Inside(px, pz, 1, 1, lotW - 2, lotD - 2) || !Inside(ex, ez, 1, 1, lotW - 2, lotD - 2)) continue;
                if (area != null && (!Inside(px, pz, area[0], area[1], area[2], area[3]) || !Inside(ex, ez, area[0], area[1], area[2], area[3]))) continue;
                res.Add(new int[] { px, pz });
            }
            return res;
        }

        static bool Inside(int x, int z, int x0, int z0, int x1, int z1) { return x >= x0 && x <= x1 && z >= z0 && z <= z1; }

        // The basement rectangle to dig: ref's run plus margin, plus `ahead` tiles beyond its bottom end (against its facing,
        // room for an inline / switchback flight), clamped to the lot's inner tiles. x0, z0, x1, z1.
        public static int[] DigRect(int bx, int bz, int tx, int tz, int refFacing, int margin, int ahead, int lotW, int lotD)
        {
            int[] f = Step(refFacing);
            int x0 = Math.Min(bx, tx) - margin, x1 = Math.Max(bx, tx) + margin, z0 = Math.Min(bz, tz) - margin, z1 = Math.Max(bz, tz) + margin;
            if (f[0] > 0) x0 -= ahead; else if (f[0] < 0) x1 += ahead;
            if (f[1] > 0) z0 -= ahead; else if (f[1] < 0) z1 += ahead;
            return new int[] { Math.Max(1, x0), Math.Max(1, z0), Math.Min(lotW - 2, x1), Math.Min(lotD - 2, z1) };
        }
    }
}
