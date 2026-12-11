using System;

namespace Ts3Fixes
{
    // Game-independent decisions of StandWaitDead.cs (docs/686 §7b), checked offline by tools/selftest/standwaitdead.
    //
    // The game's obstacle stand-and-wait is for blockers that leave by themselves (other Sims). A blocked cycle whose
    // replan answers "no destination" (FailedBecauseNoDestinationSpecified), or "no path" with no blocker named
    // (FailedBecauseNoPathToDestination, blocker None), is "dead" once a plan without people has failed the same way: no
    // Sim moving away can fix it, and the wait only runs to the game's timeout, which then fails the route. After
    // deadCycles such cycles in a row the wait ends the way that timeout ends it. An unseen townie may instead be clipped
    // to the route's goal (after the clip grace, goal free of Sims, no crib there, no player-locked door).
    public static class StandWaitDeadCore
    {
        public const int kAnsOther = 0, kAnsNoDest = 1, kAnsNoPath = 2;
        public static readonly string[] kAnsNames = { "other", "no destination", "no path, no blocker" };

        public const int kKeep = 0, kEnd = 1, kWould = 2, kExempt = 3, kProbe = 4, kHeld = 5, kWouldProbe = 6;

        // Names for the standwait: line's end (index = StandWaitDead's end, 0 = not ended by it).
        public static readonly string[] kEndNames = { "", "gave up (waiting cannot help)", "clipped to the goal (unseen, no path)" };
        public const int kEndByDead = 1, kEndByClip = 2;

        public static int Answer(bool noDest, bool noPath, bool blockerNone)
        {
            if (noDest) return kAnsNoDest;
            if (noPath && blockerNone) return kAnsNoPath;
            return kAnsOther;
        }

        // answer: this cycle's replan; deadRun: dead cycles in a row, this one included; confirmed: a plan without people
        // (unseenrelax's, standwaitfix's pass plan or our probe) failed with a dead answer in this wait; probed: our own
        // people-free plan already ran in this wait (once per wait); held: a baby or toddler is the target (cribwait's case).
        public static int Decide(int answer, int deadRun, int deadCycles, bool confirmed, bool probed, bool held, bool fixOn, bool inScope)
        {
            if (answer == kAnsOther || deadCycles <= 0 || deadRun < deadCycles) return kKeep;
            if (held) return kHeld;
            if (!fixOn) return confirmed ? kWould : kWouldProbe;
            if (!inScope) return kExempt;
            if (confirmed) return kEnd;
            return probed ? kKeep : kProbe;  // a probe that found the way open without people: people are the blocker, the game's wait
        }

        // A clip instead of the end: only an unseen townie (never a household Sim or a player's order), after the grace,
        // to a goal that exists, that no Sim stands on, with no crib and no player-locked door.
        public static bool Clip(bool clipOn, bool unseenNpc, bool playerOrder, bool hasGoal, float elapsedMin, float graceMin, bool goalHasSim, bool goalCrib, bool doorLocked)
        {
            if (!clipOn || !unseenNpc || playerOrder || !hasGoal) return false;
            if (!(elapsedMin >= (graceMin > 0f ? graceMin : 0f))) return false;
            return !goalHasSim && !goalCrib && !doorLocked;
        }

        // The clip's doorLocked: the goal room is closed to the Sim by the player's door locks, or a door refused the Sim
        // in the last plan (SimRoutingComponent.LockedDoorsDuringPlan: a lock anywhere on the way, not only at the goal
        // room), or a privacy situation of the goal room holds for it.
        public static bool Closed(bool roomDoorLocked, int planLockedDoors, int lockingPrivacy)
        {
            return roomDoorLocked || planLockedDoors > 0 || lockingPrivacy > 0;
        }

        // How the clip moves the Sim. A snap is a short step, never a walk's worth: the goal on the Sim's lot and level,
        // routable for it, and within kSnapMax. Any other goal is walked to through objects (walkPlanned: that plan
        // succeeded; walls and doors still count), unless the walk ends on a Sim. kMoveNone = no clip, the game's end.
        public const int kMoveNone = 0, kMoveSnap = 1, kMoveWalk = 2;
        public const float kSnapMax = 3f;
        public static int Move(bool sameLotLevel, bool goalRoutable, float dist, bool walkPlanned, bool walkEndsOnSim)
        {
            if (sameLotLevel && goalRoutable && dist >= 0f && dist <= kSnapMax) return kMoveSnap;
            return walkPlanned && !walkEndsOnSim ? kMoveWalk : kMoveNone;
        }
    }
}
