using System;
using System.Collections.Generic;

namespace Ts3Agent
{
    // Game-independent part of camera {world: true} (tools/selftest/worldview checks it): the camera target for a high view over
    // the town that does not page lots in. ts3fixes' clouded must-load treats a lot as near the camera when the 2-D distance
    // from the camera target (or eye) to the lot rectangle is under kCldFarM = 250 m (CloudedCensus.CldDist, CloudedHouseholdCore
    // .CameraNear; height is ignored), so the target goes to the emptiest spot of the lot area: the point with at least
    // `need` m to every lot centre (lot half-size pad + 250 + the eye's back offset), closest to the centre of the lots; when no
    // point is that clear, the clearest one (the caller reports clear_m so a human sees it).
    // shortcut: lot centres plus a fixed 64 m half-size pad stand in for the lot rectangles (CldDist's own fallback); a lot
    // bigger than that can still page in at the edge. Upgrade to Lot.Corners if a run shows a page-in from the hold window.
    public static class WorldView
    {
        public const float NearM = 250f, LotPadM = 64f;

        // metres from (x, z) to the nearest lot edge (centre distance minus pad); MaxValue with no lots
        public static float Clear(float[] xs, float[] zs, float x, float z)
        {
            float c = float.MaxValue;
            for (int i = 0; i < xs.Length; i++) c = Math.Min(c, (float)Math.Sqrt((xs[i] - x) * (xs[i] - x) + (zs[i] - z) * (zs[i] - z)) - LotPadM);
            return c;
        }

        // The look-at point for an eye at (ex, ez): on the line from the eye to the lots' centroid, the farthest point that still keeps
        // NearM from every lot, so the view faces the town while the target stays out of must-load range. An eye that is not clear
        // itself (no clear spot anywhere) gets a point 1 m toward the centroid.
        public static void Aim(float[] xs, float[] zs, float ex, float ez, out float tx, out float tz)
        {
            float cx = 0, cz = 0; int n = xs.Length;
            for (int i = 0; i < n; i++) { cx += xs[i] / n; cz += zs[i] / n; }
            float dx = cx - ex, dz = cz - ez, len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (n == 0 || len < 1f) { tx = ex; tz = ez + 1f; return; }
            dx /= len; dz /= len;
            float t = 1f;
            for (float s = 5f; s <= len; s += 5f) { if (Clear(xs, zs, ex + dx * s, ez + dz * s) < NearM) break; t = s; }
            tx = ex + dx * t; tz = ez + dz * t;
        }

        // xs/zs: lot centres. Returns target x/z and the clearance (m, centre distance minus pad) of that spot.
        // margin: metres the search grid reaches past the lots' bounding box (the eye may sit over the sea or empty ground outside).
        public static void Pick(float[] xs, float[] zs, float back, out float tx, out float tz, out float clearM) { Pick(xs, zs, back, 0f, out tx, out tz, out clearM); }

        public static void Pick(float[] xs, float[] zs, float back, float margin, out float tx, out float tz, out float clearM)
        {
            tx = 0; tz = 0; clearM = 0;
            int n = xs.Length;
            if (n == 0) return;
            float minX = xs[0], maxX = xs[0], minZ = zs[0], maxZ = zs[0], cx = 0, cz = 0;
            for (int i = 0; i < n; i++)
            {
                minX = Math.Min(minX, xs[i]); maxX = Math.Max(maxX, xs[i]); minZ = Math.Min(minZ, zs[i]); maxZ = Math.Max(maxZ, zs[i]);
                cx += xs[i] / n; cz += zs[i] / n;
            }
            minX -= margin; maxX += margin; minZ -= margin; maxZ += margin;
            float need = NearM + back + 20f;
            bool haveOk = false; float bestClear = float.MinValue, bestD = float.MaxValue;
            const int G = 48;
            for (int gx = 0; gx <= G; gx++)
                for (int gz = 0; gz <= G; gz++)
                {
                    float px = minX + (maxX - minX) * gx / G, pz = minZ + (maxZ - minZ) * gz / G;
                    float clear = Clear(xs, zs, px, pz);
                    float d = (px - cx) * (px - cx) + (pz - cz) * (pz - cz);
                    bool ok = clear >= need;
                    if (ok ? (!haveOk || d < bestD) : (!haveOk && clear > bestClear))
                    {
                        haveOk |= ok; bestClear = clear; bestD = d; tx = px; tz = pz; clearM = clear;
                    }
                }
        }
    }
}
