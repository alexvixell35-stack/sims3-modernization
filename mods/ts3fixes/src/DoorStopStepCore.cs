using System;

namespace Ts3Fixes
{
    // Game-independent rules of DoorStopStep.cs (doorstopstep, docs/704 §9), checked offline by tools/selftest/doorstopstep.
    //
    // A walk that stops inside a door's portal (on the lane between the door's two lane ends) short of its goal leaves the
    // Sim standing in the doorway. When the Sim then starts something it does where it stands (a cell phone call, an idle
    // loop), it stays there, and its footprint on the lane closes the door to every plan (docs/686 §7a, docs/704 §8: the
    // player log's Michael on the door spot taking a call). Here: such a walk end marks the Sim; at its next phone use or
    // idle, on its own task, it first walks a short way to the nearest free floor spot just off the lane, on either side
    // of the door. Nothing is cancelled, pushed, teleported or redirected.
    public static class DoorStopStepCore
    {
        public const float kFootprint = 0.5f;   // within this of the segment between a lane's two ends: in the portal (standwaitlane's 0.5 m holder radius)
        public const float kLevelDy = 1.5f;     // a lane end more than this above or below the Sim is on another floor (PetRelaxCore.kLevelDy)
        public const float kShort = 0.5f;       // the walk ended at least this far from its goal (a goal on the door spot itself is no cut walk)
        public const float kStillAt = 0.15f;    // the mark holds while the Sim stands within this of where its walk stopped
        public const float kMarkMaxMin = 60f;   // a mark older than this (sim-min) is dropped
        public const float kCooldownMin = 5f;   // one step per Sim per this many sim-min
        public const float kSpotClear = 0.75f;  // a spot keeps this far from every lane end (LaneIdleCore.kSpotClear)
        public const float kFree = 0.5f;        // no other Sim within this of the spot (never end on a Sim)
        public const float kMaxWalk = 2.0f;     // the planned walk: no longer than this (half the door and a step)

        public const int kStep = 0, kStepOrder = 1, kStale = 2, kMoved = 3, kOutside = 4, kRouting = 5, kPrivacy = 6, kExempt = 7,
            kSynced = 8, kPosture = 9, kCooldown = 10, kAtObject = 11;
        public static readonly string[] kNames = { "step", "step (the player's order runs after it)", "mark stale", "moved since",
            "not in the portal now", "routing", "in a privacy situation", "household (doorstopstephh off)",
            "in a sync with another Sim (a social or jig placement)", "not standing", "stepped a moment ago",
            "at an object (in an interaction with an object)" };

        // Distance in the floor plane from p to the segment a-b.
        public static float SegDist(float px, float pz, float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            float len2 = dx * dx + dz * dz;
            float t = len2 < 1e-6f ? 0f : ((px - ax) * dx + (pz - az) * dz) / len2;
            if (t < 0f) t = 0f; else if (t > 1f) t = 1f;
            float qx = ax + t * dx - px, qz = az + t * dz - pz;
            return (float)Math.Sqrt(qx * qx + qz * qz);
        }

        // p stands in the portal of the lane a-b: on its floor and within kFootprint of the segment between its ends.
        public static bool InPortal(float px, float py, float pz, float ax, float ay, float az, float bx, float by, float bz)
        {
            if (Math.Abs(py - Math.Min(ay, by)) > kLevelDy) return false;
            return SegDist(px, pz, ax, az, bx, bz) <= kFootprint;
        }

        // A walk that answered false marks its Sim when it stopped in a door's portal at least kShort from its goal.
        // goalDist < 0: the goal is unknown (no mark).
        public static bool MarkDue(bool inPortal, float goalDist)
        {
            return inPortal && goalDist >= kShort;
        }

        // What a marked Sim does at its next phone use or idle.
        //   ageMin: sim-min since the mark; movedM: metres from where the walk stopped; inPortal: still in a door's portal;
        //   routing: walking; privacy: the Sim of a privacy situation; household: player-controlled; hhOn: doorstopstephh;
        //   synced: in a social / jig sync with a target; standing: standing posture; sinceStepMin: since this Sim's last
        //   step (negative = never); playerOrder: its running (else head) interaction is the player's (it still runs, after
        //   the step: nothing is cancelled or redirected).
        public static int Decide(float ageMin, float movedM, bool inPortal, bool routing, bool privacy, bool household, bool hhOn,
            bool synced, bool standing, float sinceStepMin, bool playerOrder)
        {
            if (!(ageMin >= 0f) || ageMin > kMarkMaxMin) return kStale;
            if (!(movedM >= 0f) || movedM > kStillAt) return kMoved;
            if (!inPortal) return kOutside;
            if (routing) return kRouting;
            if (privacy) return kPrivacy;
            if (household && !hhOn) return kExempt;
            if (synced) return kSynced;
            if (!standing) return kPosture;
            if (sinceStepMin >= 0f && sinceStepMin < kCooldownMin) return kCooldown;
            return playerOrder ? kStepOrder : kStep;
        }

        // At an idle (Sim.LoopIdle also runs inside interactions at an object's slot: a sink, a counter): a step stays a step
        // only with no interaction, or one whose target is a Sim (itself included) or sits in an inventory (a phone).
        public static int AtObject(int step, bool hasInteraction, bool targetIsSim, bool targetInInventory)
        {
            if (step != kStep && step != kStepOrder) return step;
            return hasInteraction && !targetIsSim && !targetInInventory ? kAtObject : step;
        }

        public static bool Steps(int step) { return step == kStep || step == kStepOrder; }

        // Candidate spots just off the lane, beyond its ends: the end nearer the Sim first, then the far one; per end
        // straight out 0.8 m, 1.0 m, 1.0 m with 0.45 m to either side, 1.25 m. i = 0 .. kCount - 1.
        static readonly float[] kOut = { 0.8f, 1.0f, 1.0f, 1.0f, 1.25f };
        static readonly float[] kSide = { 0f, 0f, 0.45f, -0.45f, 0f };
        public static readonly int kCount = 2 * kOut.Length;
        public static bool Candidate(int i, float px, float pz, float ax, float az, float bx, float bz, out float cx, out float cz)
        {
            cx = px; cz = pz;
            if (i < 0 || i >= kCount) return false;
            float dx = bx - ax, dz = bz - az;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 0.01f) return false;
            dx /= len; dz /= len;
            float t = (px - ax) * dx + (pz - az) * dz;  // along a->b
            bool nearA = t <= len * 0.5f;
            bool atA = (i < kOut.Length) == nearA;
            int k = i % kOut.Length;
            float ox = atA ? -dx : dx, oz = atA ? -dz : dz;  // outward from that end
            float ex = atA ? ax : bx, ez = atA ? az : bz;
            cx = ex + ox * kOut[k] - oz * kSide[k];
            cz = ez + oz * kOut[k] + ox * kSide[k];
            return true;
        }

        // A candidate is taken when it lies on the Sim's lot, keeps kSpotClear from every lane end (nearestEnd), has no other
        // Sim within kFree, no crib near, and is routable.
        public static bool SpotOk(bool sameLot, float nearestEnd, bool simNear, bool crib, bool routable)
        {
            return sameLot && nearestEnd >= kSpotClear && !simNear && !crib && routable;
        }

        public static bool WalkOk(float length)
        {
            return length >= 0f && length <= kMaxWalk;
        }
    }
}
