using System;

namespace Ts3Fixes
{
    // Game-independent rules of LaneIdle.cs (laneidlenudge, docs/686 §7f), checked offline by tools/selftest/laneidle.
    //
    // A Sim that stands still in an interaction (an idle loop: a story's parent, a social's partner waiting, a Sim waiting to
    // join a conversation, TeachToWalk's adult) on a lane end of a door closes that door to every plan (docs/686 §7a: the
    // portal edge's lane-end cell test reads standing footprints). The game asks such Sims to step away only when another Sim
    // arrives after a plan that succeeded (Door.DoAdditionalLaneChecks), and its push (PushSimsStatic) is not taken by a Sim
    // that runs an interaction. Here: a plan that fails "destination portal locked" with no lock answering marks the Sims on
    // the lane ends of the doors at its start and goal; each marked Sim, at its own next idle (Sim.LoopIdle, on its own task),
    // walks a short way to a free spot of its own room. Nothing is cancelled, pushed, teleported or redirected.
    public static class LaneIdleCore
    {
        public const float kLaneRadius = 0.5f;   // Door.DoAdditionalLaneChecks / standwaitlane: a Sim within this of a lane slot holds it
        public const float kSpotClear = 0.75f;   // a spot keeps this far from every lane end (the holder radius plus a Sim's footprint)
        public const float kFree = 0.5f;         // no other Sim within this of the spot (never end on a Sim)
        public const float kMaxWalk = 1.0f;      // a planned walk longer than this (a detour round furniture) is not taken: a short step only
        public const float kNearMax = 0.45f;     // a player's order: only a shift under 0.5 m
        public const float kFreshMin = 3f;       // a mark older than this (sim-min) is dropped at the idle
        public const float kCooldownMin = 5f;    // one step per Sim per this many sim-min (no back and forth)
        public const float kNoIdleMin = 2f;      // a mark this old, holder still there and not idled: report "no idle point"

        public const int kStep = 0, kStepNear = 1, kStale = 2, kOffEnd = 3, kRouting = 4, kPrivacy = 5, kExempt = 6,
            kSynced = 7, kPosture = 8, kCooldown = 9, kAtObject = 10;
        public static readonly string[] kNames = { "step", "step under 0.5 m (player's order)", "mark stale", "off the lane end now",
            "routing", "in a privacy situation", "household (laneidlenudgehh off)", "in a sync with a Sim other than the blocked one",
            "not standing", "stepped a moment ago", "at an object (in an interaction with an object)" };

        // What a marked Sim does at its idle.
        //   ageMin: sim-min since the mark; onEnd: still within kLaneRadius of the marked lane end; routing: walking;
        //   privacy: the Sim of a privacy situation (never moved by this rule); household: player-controlled; hhOn: laneidlenudgehh;
        //   synced: in a social / jig sync with a target; syncWithFailer: that target is the Sim whose plan failed (its partner
        //   coming to it: stepping helps it); standing: standing posture; sinceStepMin: sim-min since this Sim's last step
        //   (negative = never); playerOrder: its running interaction is the player's (only a shift under 0.5 m).
        public static int Decide(float ageMin, bool onEnd, bool routing, bool privacy, bool household, bool hhOn, bool synced,
            bool syncWithFailer, bool standing, float sinceStepMin, bool playerOrder)
        {
            if (!(ageMin >= 0f) || ageMin > kFreshMin) return kStale;
            if (!onEnd) return kOffEnd;
            if (routing) return kRouting;
            if (privacy) return kPrivacy;
            if (household && !hhOn) return kExempt;
            if (synced && !syncWithFailer) return kSynced;
            if (!standing) return kPosture;
            if (sinceStepMin >= 0f && sinceStepMin < kCooldownMin) return kCooldown;
            return playerOrder ? kStepNear : kStep;
        }

        // Sim.LoopIdle also runs inside interactions (review r6 F5): a Sim standing at an object's routing slot mid
        // interaction (sink, counter, stove) must not be walked off it. A step stays a step only when the Sim runs no
        // interaction, its target is a Sim (itself included) or its target sits in an inventory (docs/704 §3: a phone, a
        // handheld; the Sim stands at no object's slot); any other answer of Decide is kept as it is.
        public static int AtObject(int step, bool hasInteraction, bool targetIsSim, bool targetInInventory)
        {
            if (step != kStep && step != kStepNear) return step;
            return hasInteraction && !targetIsSim && !targetInInventory ? kAtObject : step;
        }

        // docs/704 §3: a marked holder whose interaction targets an object in an inventory (Phone.Call: its chat loop waits on
        // WaitForExitReason and never reaches LoopIdle, so the idle step never comes) gets EA's own push at the mark, the
        // door's push forced out of the interaction (RoutingComponent.PushSimsStatic, bForceAllowPushOutOfInteraction, at the
        // blocked Sim's inherited priority: EA's priority rule decides whether it is taken). Only a full step (kStep: not a
        // player's order, which gets a shift under 0.5 m only, not household without laneidlenudgehh, not within the cooldown).
        public static bool PushDue(int step, bool targetInInventory)
        {
            return step == kStep && targetInInventory;
        }

        // standwaitlaneclip waits for this rule (review r6 F4): the waiter is not clipped through the door while a holder
        // it marked can still step off at its next idle, or just did. marked: a holder carries a mark of this waiter that
        // may hold (not one re-made after its idle kept it); sinceFirstMin: sim-min since the youngest such mark was first
        // made (past kNoIdleMin the holder has no idle point: no hold); sinceStepMin: sim-min since a holder began a step
        // for this waiter (negative = never). Bounded: at most kNoIdleMin per mark and per step.
        public static bool HoldClip(bool nudgeOn, bool marked, float sinceFirstMin, float sinceStepMin)
        {
            if (!nudgeOn) return false;
            if (marked && sinceFirstMin >= 0f && sinceFirstMin < kNoIdleMin) return true;
            return sinceStepMin >= 0f && sinceStepMin < kNoIdleMin;
        }

        // Candidate spots round the Sim: rings of 0.6, 0.8 and 0.95 m (a player's order: 0.45 m only), the direction away from
        // the lane end first, then alternating to both sides in 45-degree turns. i = 0 .. Count(near) - 1.
        static readonly float[] kRings = { 0.6f, 0.8f, 0.95f };
        static readonly int[] kTurns = { 0, 1, -1, 2, -2, 3, -3, 4 };
        public static int Count(bool near) { return near ? kTurns.Length : kTurns.Length * kRings.Length; }

        public static bool Candidate(int i, bool near, float x, float z, float ex, float ez, out float cx, out float cz)
        {
            cx = x; cz = z;
            if (i < 0 || i >= Count(near)) return false;
            float dx = x - ex, dz = z - ez;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            if (len < 0.01f) { dx = 1f; dz = 0f; } else { dx /= len; dz /= len; }
            double a = kTurns[i % kTurns.Length] * (Math.PI / 4.0);
            float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a);
            float r = near ? kNearMax : kRings[i / kTurns.Length];
            cx = x + (dx * cos - dz * sin) * r;
            cz = z + (dx * sin + dz * cos) * r;
            return true;
        }

        // A candidate spot is taken when it lies in the Sim's own room, keeps kSpotClear from every lane end (nearestEnd = its
        // distance to the closest one), has no other Sim within kFree, no crib near and is routable.
        public static bool SpotOk(bool sameRoom, float nearestEnd, bool simNear, bool crib, bool routable)
        {
            return sameRoom && nearestEnd >= kSpotClear && !simNear && !crib && routable;
        }

        // The planned walk: taken when it is no longer than kMaxWalk (a player's order: under 0.5 m).
        public static bool WalkOk(float length, bool near)
        {
            return length >= 0f && (near ? length < 0.5f : length <= kMaxWalk);
        }
    }
}
