using System;
using System.Collections.Generic;

namespace Ts3Fixes
{
    // FS-11 of docs/340 §6.3 (2026-12-04): the near detector of docs/355 §2.1-2.3, §2.6, §2.7 without game types, checked
    // offline by tools/selftest/farsimring. Units: cm, ms of real time (the viewer speed only, §2.2), ids.
    //   - viewers: one slot per viewer point; speed = the last 4 sample steps over real time; a step of JumpCm or more is a
    //     jump (§2.7): speed 0 for the next 4 samples, and the caller scans at once.
    //   - near scan trigger (§2.2 step 1): a viewer moved NearStepCm or more from its anchor; then every anchor moves.
    //   - ring (§2.3): near(x) = some viewer's lead segment [p, p + dir(v) * lead] is closer than R_live + RingMinCm, with
    //     lead = min(|v| * LeadMs, LeadMax) and LeadMax = max(0, R_far - GapCm - R_live - RingMinCm), so near never reaches
    //     within GapCm of R_far (the space half of the no-flap proof, §2.5).
    //   - place grid (§2.2 step 3): a hash map of CellCm cells, one cell per id, no world-size constant (docs/320 rule).
    //   - TTV (§2.6): restore order, smallest first, ties by id.
    //   - per-frame budgets of the spread queue: GoLiveOps budgeted restores, GoFarOps parks.
    public sealed class FarSimRingCore
    {
        public int RingMinCm = 2500, LeadMs = 2000, NearStepCm = 2000, JumpCm = 15000, GapCm = 5000, CellCm = 6400, GoLiveOps = 4, GoFarOps = 4;

        sealed class V { public long X, Z, AX, AZ, QX, QZ, T = -1; public readonly long[] Vx = new long[4], Vz = new long[4]; public int N, Hold; }
        readonly List<V> mV = new List<V>();
        public int Scans, Jumps, GoFarUsed, GoLiveUsed, BudgetOver;

        public int Viewers { get { return mV.Count; } }

        // A new viewer set (count changed, world change): slots dropped, the next NeedScan is true.
        public void ResetViewers(int n) { mV.Clear(); for (int i = 0; i < n; i++) mV.Add(new V()); }

        // One sample of viewer i at real time ms. True: a jump (§2.7).
        public bool Sample(int i, long x, long z, long ms)
        {
            V v = mV[i];
            bool jump = false;
            if (v.T >= 0)
            {
                long dx = x - v.X, dz = z - v.Z, dt = ms - v.T;
                if (dx * dx + dz * dz >= (long)JumpCm * JumpCm) { jump = true; Jumps++; v.Hold = 4; v.N = 0; }
                else if (dt > 0 && v.Hold == 0) { v.Vx[v.N % 4] = dx * 1000 / dt; v.Vz[v.N % 4] = dz * 1000 / dt; v.N++; }
                else if (v.Hold > 0) v.Hold--;
            }
            else { v.AX = x; v.AZ = z; }
            v.X = x; v.Z = z; v.T = ms;
            return jump;
        }

        // §2.2 step 1. Also true for a viewer that never had an anchor.
        public bool NeedScan()
        {
            bool need = false;
            foreach (V v in mV) { long dx = v.X - v.AX, dz = v.Z - v.AZ; if (dx * dx + dz * dz >= (long)NearStepCm * NearStepCm) need = true; }
            if (!need) return false;
            foreach (V v in mV) { v.AX = v.X; v.AZ = v.Z; }
            return true;
        }

        public void Speed(int i, out long vx, out long vz)
        {
            V v = mV[i];
            vx = vz = 0;
            int n = Math.Min(v.N, 4);
            if (n == 0 || v.Hold > 0) return;
            for (int k = 0; k < n; k++) { vx += v.Vx[k]; vz += v.Vz[k]; }
            vx /= n; vz /= n;
        }

        public long LeadMax(int liveCm, int farCm) { return Math.Max(0, farCm - GapCm - liveCm - RingMinCm); }

        // The lead segments for this scan (§2.3). Call before Near / Ttv / Box.
        public void Lead(int liveCm, int farCm)
        {
            long max = LeadMax(liveCm, farCm);
            for (int i = 0; i < mV.Count; i++)
            {
                V v = mV[i];
                long vx, vz;
                Speed(i, out vx, out vz);
                double sp = Math.Sqrt((double)vx * vx + (double)vz * vz);
                double lead = Math.Min(sp * LeadMs / 1000.0, max);
                v.QX = sp > 0 ? v.X + (long)(vx / sp * lead) : v.X;
                v.QZ = sp > 0 ? v.Z + (long)(vz / sp * lead) : v.Z;
            }
        }

        static double SegDist(long px, long pz, long ax, long az, long bx, long bz)
        {
            double dx = bx - ax, dz = bz - az, l = dx * dx + dz * dz, t = l > 0 ? ((px - ax) * dx + (pz - az) * dz) / l : 0;
            if (t < 0) t = 0; else if (t > 1) t = 1;
            double ex = px - (ax + t * dx), ez = pz - (az + t * dz);
            return Math.Sqrt(ex * ex + ez * ez);
        }

        public bool Near(long x, long z, int liveCm)
        {
            foreach (V v in mV) if (v.T >= 0 && SegDist(x, z, v.X, v.Z, v.QX, v.QZ) < liveCm + RingMinCm) return true;
            return false;
        }

        // §2.6: real ms until the place reaches R_live of the nearest viewer at its speed toward it (at least 5 m/s).
        public long Ttv(long x, long z, int liveCm)
        {
            long best = long.MaxValue;
            for (int i = 0; i < mV.Count; i++)
            {
                V v = mV[i];
                if (v.T < 0) continue;
                long vx, vz;
                Speed(i, out vx, out vz);
                double dx = x - v.X, dz = z - v.Z, d = Math.Sqrt(dx * dx + dz * dz), toward = d > 0 ? (vx * dx + vz * dz) / d : 0;
                long ms = (long)(Math.Max(0, d - liveCm) * 1000.0 / Math.Max(toward, 500.0));
                if (ms < best) best = ms;
            }
            return best;
        }

        // ---- place grid ----
        readonly Dictionary<long, List<ulong>> mCells = new Dictionary<long, List<ulong>>();
        readonly Dictionary<ulong, long> mCellOf = new Dictionary<ulong, long>();
        readonly Dictionary<ulong, long> mX = new Dictionary<ulong, long>(), mZ = new Dictionary<ulong, long>();

        public int Entries { get { return mCellOf.Count; } }
        public int Cells { get { return mCells.Count; } }
        long Cell(long x, long z) { long cx = (long)Math.Floor((double)x / CellCm), cz = (long)Math.Floor((double)z / CellCm); return (cx << 32) ^ (cz & 0xFFFFFFFFL); }

        public void Put(ulong id, long x, long z)
        {
            Remove(id);
            long c = Cell(x, z);
            List<ulong> l;
            if (!mCells.TryGetValue(c, out l)) mCells[c] = l = new List<ulong>();
            l.Add(id);
            mCellOf[id] = c; mX[id] = x; mZ[id] = z;
        }

        public bool Remove(ulong id)
        {
            long c;
            if (!mCellOf.TryGetValue(id, out c)) return false;
            List<ulong> l = mCells[c];
            l.Remove(id);
            if (l.Count == 0) mCells.Remove(c);
            mCellOf.Remove(id); mX.Remove(id); mZ.Remove(id);
            return true;
        }

        public void Clear() { mCells.Clear(); mCellOf.Clear(); mX.Clear(); mZ.Clear(); }
        public bool Place(ulong id, out long x, out long z) { z = 0; return mX.TryGetValue(id, out x) && mZ.TryGetValue(id, out z); }

        // §2.2 steps 3-4: the ids whose place is near (exact test), id order. Walks the cells of each segment's box grown by
        // R_live + RingMinCm, or every cell when that is fewer.
        public List<ulong> NearIds(int liveCm)
        {
            List<ulong> hit = new List<ulong>();
            if (mCellOf.Count == 0) return hit;
            long grow = liveCm + RingMinCm;
            List<long> keys = new List<long>();
            foreach (V v in mV)
            {
                if (v.T < 0) continue;
                long x0 = Math.Min(v.X, v.QX) - grow, x1 = Math.Max(v.X, v.QX) + grow, z0 = Math.Min(v.Z, v.QZ) - grow, z1 = Math.Max(v.Z, v.QZ) + grow;
                long cx0 = (long)Math.Floor((double)x0 / CellCm), cx1 = (long)Math.Floor((double)x1 / CellCm), cz0 = (long)Math.Floor((double)z0 / CellCm), cz1 = (long)Math.Floor((double)z1 / CellCm);
                if ((cx1 - cx0 + 1) * (cz1 - cz0 + 1) >= mCells.Count) { keys.Clear(); keys.AddRange(mCells.Keys); break; }
                for (long cx = cx0; cx <= cx1; cx++) for (long cz = cz0; cz <= cz1; cz++) { long k = (cx << 32) ^ (cz & 0xFFFFFFFFL); if (mCells.ContainsKey(k) && !keys.Contains(k)) keys.Add(k); }
            }
            foreach (long k in keys)
                foreach (ulong id in mCells[k]) if (Near(mX[id], mZ[id], liveCm) && !hit.Contains(id)) hit.Add(id);
            hit.Sort();
            return hit;
        }

        // ---- spread queue budgets (one frame = one run of the far task) ----
        public void BeginFrame() { GoFarUsed = GoLiveUsed = 0; }
        public bool TakeGoFar() { if (GoFarUsed >= GoFarOps) return false; GoFarUsed++; return true; }
        public bool TakeGoLive() { if (GoLiveUsed >= GoLiveOps) return false; GoLiveUsed++; return true; }
        public bool GoLiveLeft() { return GoLiveUsed < GoLiveOps; }   // asks, takes nothing
        public void CountGoLive() { if (++GoLiveUsed > GoLiveOps) BudgetOver++; }  // line 7 check: never above the budget
    }
}
// mutant: ["near ring cap dropped","double lead = Math.Min(sp * LeadMs / 1000.0, max);","double lead = sp * LeadMs / 1000.0;"]
// mutant: ["speed kept after a jump","v.Hold = 4; v.N = 0;","v.Hold = 4;"]
// mutant: ["hold after a jump too short","v.Hold = 4; v.N = 0;","v.Hold = 3; v.N = 0;"]
// mutant: ["anchor not moved by a scan","foreach (V v in mV) { v.AX = v.X; v.AZ = v.Z; }",""]
// mutant: ["empty cell leaks","if (l.Count == 0) mCells.Remove(c);",""]
// mutant: ["restore budget off by one","if (GoLiveUsed >= GoLiveOps) return false;","if (GoLiveUsed > GoLiveOps) return false;"]
// mutant: ["ask says yes with the budget used up","return GoLiveUsed < GoLiveOps;","return GoLiveUsed <= GoLiveOps;"]
