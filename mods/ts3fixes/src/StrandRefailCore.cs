using System.Collections.Generic;

namespace Ts3Fixes
{
    // strandrefail rule (StrandRefail.cs). Pure, no game types, so tools/selftest/strandrefail can run it offline.
    // One row per NPC (unseen, or seen: SeenScope): the start spot of its current streak of quick no-path plans (plans the unseen fallback marked
    // and did not cut) and the goals those plans had. The streak proves the START is the problem, not a goal, when
    // kGoals goals at least kGoalSepM apart all failed with no path from one spot the Sim never left (kMoveM), the
    // first of them at least kGraceMs ago (the 2-3 s grace for an unseen snap) and none older than kWindowMs.
    // Any plan that succeeded clears the row; a plan from another spot starts a new streak there.
    // One table for both scopes: an unseen NPC's marked plans and a seen NPC's plans (SeenScope) feed the same row, so a streak
    // begun in view and finished out of view (or the other way) still counts; the scope at the verdict picks the answer.
    public sealed class StrandRefailCore
    {
        public const int kGoals = 3, kMaxGoals = 4, kMax = 256;
        public const float kGoalSepM = 8f, kMoveM = 0.5f;
        public const int kGraceMs = 3000, kWindowMs = 600000;
        public const int kNoPath = 16;  // RoutePlanResultType.FailedBecauseNoPathToDestination [verified, decompiled]
        // Note answers
        public const int kNone = 0, kCounted = 1, kStrand = 2, kCleared = 3, kMoved = 4, kFull = 5;

        // Seen arm. SeenScope: UnseenFallbackCore's why codes of a known NPC the player sees (kActiveLot 4, kOnScreen 5,
        // kNearViewers 6, kSocialSeen 8). Not 0 (unseen: the cut recovery), not household / selected / unknown scope (1-3), not
        // kHeld 7 (one of our own holds), not kGoalHousehold 9 or kBirth 10 (routes kept for the household and births).
        public static bool SeenScope(int why) { return why == 4 || why == 5 || why == 6 || why == 8; }
        // [verified, decompiled] LotManager.RunStuckCheckHelper: kMaxAttempts 3 rounds, each an alarm RandomUtil.GetFloat(20, 60)
        // sim-minutes after the last. One arming by us is not repeated for a Sim while a chain it started may still run
        // (3 x 60 = 180 sim-minutes), so we never stack chains of our own; the nightly arming stays EA's.
        public const int kEaRounds = 3, kEaMaxDelayMin = 60, kArmHoldMin = kEaRounds * kEaMaxDelayMin;

        readonly Dictionary<ulong, long> mArmed = new Dictionary<ulong, long>();
        public int ArmedCount { get { return mArmed.Count; } }

        // true = arm EA's check for this Sim now (recorded); false = armed by us less than kArmHoldMin sim-minutes ago
        public bool MayArm(ulong sim, long nowMin)
        {
            long t;
            if (mArmed.TryGetValue(sim, out t) && nowMin - t < kArmHoldMin && nowMin >= t) return false;
            if (mArmed.Count >= kMax) mArmed.Clear();  // bounded: forgets old armings, at worst one more chain
            mArmed[sim] = nowMin;
            return true;
        }

        sealed class Row
        {
            public float X, Y, Z;
            public int T0;
            public readonly float[] G = new float[kMaxGoals * 3];
            public int N;
        }

        readonly Dictionary<ulong, Row> mRows = new Dictionary<ulong, Row>();

        public int Count { get { return mRows.Count; } }
        public void Clear() { mRows.Clear(); mArmed.Clear(); }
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
