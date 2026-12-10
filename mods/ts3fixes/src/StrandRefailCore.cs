using System.Collections.Generic;

namespace Ts3Fixes
{
    // strandrefail rule (StrandRefail.cs). Pure, no game types, so tools/selftest/strandrefail can run it offline.
    // One row per unseen NPC: the start spot of its current streak of quick no-path plans (plans the unseen fallback marked
    // and did not cut) and the goals those plans had. The streak proves the START is the problem, not a goal, when
    // kGoals goals at least kGoalSepM apart all failed with no path from one spot the Sim never left (kMoveM), the
    // first of them at least kGraceMs ago (the 2-3 s grace for an unseen snap) and none older than kWindowMs.
    // Any plan that succeeded clears the row; a plan from another spot starts a new streak there.
    public sealed class StrandRefailCore
    {
        public const int kGoals = 3, kMaxGoals = 4, kMax = 256;
        public const float kGoalSepM = 8f, kMoveM = 0.5f;
        public const int kGraceMs = 3000, kWindowMs = 600000;
        public const int kNoPath = 16;  // RoutePlanResultType.FailedBecauseNoPathToDestination [verified, decompiled]
        // Note answers
        public const int kNone = 0, kCounted = 1, kStrand = 2, kCleared = 3, kMoved = 4, kFull = 5;

        sealed class Row
        {
            public float X, Y, Z;
            public int T0;
            public readonly float[] G = new float[kMaxGoals * 3];
            public int N;
        }

        readonly Dictionary<ulong, Row> mRows = new Dictionary<ulong, Row>();

        public int Count { get { return mRows.Count; } }
        public void Clear() { mRows.Clear(); }
        public void Forget(ulong sim) { mRows.Remove(sim); }

        static float D2(float ax, float ay, float az, float bx, float by, float bz)
        {
            float dx = ax - bx, dy = ay - by, dz = az - bz;
            return dx * dx + dy * dy + dz * dz;
        }

        // one finished plan of an unseen NPC: ok = it succeeded, res = its RoutePlanResultType, s = start, g = goal, now = ms
        public int Note(ulong sim, bool ok, int res, float sx, float sy, float sz, float gx, float gy, float gz, int now)
        {
            Row r;
            bool have = mRows.TryGetValue(sim, out r);
            if (ok) { if (have) mRows.Remove(sim); return have ? kCleared : kNone; }
            if (res != kNoPath) return kNone;  // a Sim blocker, a locked portal, no destination: goal-side or temporary
            int ans = kCounted;
            if (have && (D2(r.X, r.Y, r.Z, sx, sy, sz) > kMoveM * kMoveM || unchecked(now - r.T0) > kWindowMs))
            {
                mRows.Remove(sim); have = false; ans = kMoved;
            }
            if (!have)
            {
                if (mRows.Count >= kMax) { mRows.Clear(); return kFull; }  // bounded: rows of Sims gone or long moved go too
                r = new Row(); r.X = sx; r.Y = sy; r.Z = sz; r.T0 = now;
                mRows[sim] = r;
            }
            for (int i = 0; i < r.N; i++)
                if (D2(r.G[i * 3], r.G[i * 3 + 1], r.G[i * 3 + 2], gx, gy, gz) < kGoalSepM * kGoalSepM) return Due(r, now) ? kStrand : ans;
            if (r.N < kMaxGoals) { r.G[r.N * 3] = gx; r.G[r.N * 3 + 1] = gy; r.G[r.N * 3 + 2] = gz; r.N++; }
            return Due(r, now) ? kStrand : ans;
        }

        static bool Due(Row r, int now) { return r.N >= kGoals && unchecked(now - r.T0) >= kGraceMs; }
    }
}
