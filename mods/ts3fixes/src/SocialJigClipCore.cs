using System;
namespace Ts3Fixes
{
    // Game-independent rules of socialjigclip / socialjigcliphh (SocialJigClip.cs, docs/761), checked offline by
    // tools/selftest/socialjigclip.
    //
    // The case: a Sim's plan fails (no path, obstructed slots or points) and the blocker the planner names is the
    // footprint of a social jig whose interaction the Sim is not in (another pair's TeachToWalk, talk, dance, ...).
    // EA keeps that footprint for the whole social, so the Sim fails and retries for as long as the social lasts
    // (a 3.5 min TeachToWalk in the user's log, 9 failed potty-chair routes).
    //   1. the grace: the Sim stands the shared grace (HhGraceMs) and plans again as the game planned
    //   2. the jig walk: the same plan with only the blocking jigs ignored (Route.AddObjectToIgnoreForRoute; at most
    //      kMaxJigs jigs, each one a social jig the Sim is not in). Sims, other objects, walls and doors still block.
    //      Walked only when its end is outside every ignored jig, no Sim stands there and no crib is there.
    //   3. otherwise the game's answer, and the case cools down.
    // A goal inside the jig itself (between its Sims' slots) keeps the game's answer at once: that spot belongs to the
    // social in progress.
    public static class SocialJigClipCore
    {
        public const int kKeep = 0, kGrace = 1, kClip = 2;
        public const int kMaxJigs = 3;
        // the jig's own area: within kJigIn metres of the line from its centre to each of its routing slots
        public const float kJigIn = 0.4f;
        public const float kClipMax = 8f;

        // Numbers = RoutePlanResultType: 10 no destination, 14/15 obstructed slots or points, 16 no path.
        public static bool IsCase(int resultType, bool blockerIsSocialJig, bool simInThatSocial)
        {
            if (!blockerIsSocialJig || simInThatSocial) return false;
            return resultType == 10 || resultType == 14 || resultType == 15 || resultType == 16;
        }

        public static int Scope(bool human, bool player, bool on, bool hhOn) { return HhSharedCore.Scope(true, human, player, on, on && hhOn); }

        // Flat distance from (px, pz) to the segment (ax, az)-(bx, bz).
        public static float SegDist(float px, float pz, float ax, float az, float bx, float bz)
        {
            float vx = bx - ax, vz = bz - az, l2 = vx * vx + vz * vz;
            float t = l2 > 1e-6f ? ((px - ax) * vx + (pz - az) * vz) / l2 : 0f;
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            float dx = ax + t * vx - px, dz = az + t * vz - pz;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        // Inside the jig: within kJigIn of its centre or of the line to any of its slots (sx/sz: n slot positions).
        public static bool InJig(float px, float pz, float cx, float cz, float[] sx, float[] sz, int n)
        {
            if (SegDist(px, pz, cx, cz, cx, cz) < kJigIn) return true;
            for (int i = 0; i < n; i++)
                if (SegDist(px, pz, cx, cz, sx[i], sz[i]) < kJigIn) return true;
            return false;
        }

        // The jig walk's end: outside every ignored jig, no Sim, no crib, a sane length.
        public static bool EndOk(bool inJig, bool simThere, bool crib, float len)
        {
            return !inJig && !simThere && !crib && len >= 0f && len <= kClipMax;
        }

        // The next jig to ignore after a replan: still a social jig the Sim is not in, not ignored yet, under the cap.
        public static bool MoreJig(bool blockerIsSocialJig, bool simInThatSocial, bool alreadyIgnored, int ignored)
        {
            return blockerIsSocialJig && !simInThatSocial && !alreadyIgnored && ignored < kMaxJigs;
        }

        public static int Step(bool graceOk, bool clipPlanned, bool endOk)
        {
            if (graceOk) return kGrace;
            return clipPlanned && endOk ? kClip : kKeep;
        }
    }
}
// mutant: ["own social jig ignored","if (!blockerIsSocialJig || simInThatSocial) return false;","if (!blockerIsSocialJig) return false;"]
// mutant: ["walk ends on a Sim","return !inJig && !simThere && !crib","return !inJig && !crib"]
// mutant: ["walk ends inside the jig","return !inJig && !simThere","return !simThere"]
// mutant: ["same jig ignored again","&& !alreadyIgnored && ignored < kMaxJigs;","&& ignored < kMaxJigs;"]
// mutant: ["hh switch alone acts","HhSharedCore.Scope(true, human, player, on, on && hhOn);","HhSharedCore.Scope(true, human, player, on, hhOn);"]
// mutant: ["grace skipped","if (graceOk) return kGrace;",""]
