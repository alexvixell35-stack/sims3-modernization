namespace Ts3Fixes
{
    // Rules the household fixes share (docs/686 §41), checked offline by tools/selftest/hhshared. One answer each for:
    //   the grace     how long a Sim stands in a wait before a relaxation (walk through a Sim, clip to a closed seat, pull a
    //                 chair out past a neighbour) may act: 2.5 sim-min, 2.5 s at normal speed (the player's "2 or 3 second
    //                 wait"). The tunable kClipGraceMinutes is the one value; fixes that count real time use GraceMs.
    //   the scope     who a relaxation covers: the base switch = Sims the player does not control, the hh switch = household
    //                 and selected Sims, each alone; with both off every case counts as "would".
    //   the order     an action the Sim did not pick itself (the player's click, a script's push) is never moved to another
    //                 object or another Sim's turn.
    //   the snap      a Sim moved without a walk is faded out and in when the Sim, the place it leaves or the place it
    //                 lands on can be seen.
    public static class HhSharedCore
    {
        public const float kGraceMin = 2.5f;

        public static float GraceMin(float tunable) { return tunable >= 0f ? tunable : 0f; }  // NaN and negatives: no grace (as ClipWaitCore.Due)

        // npcclipgrace (docs/893 §3, default off): the grace of a Sim the player does not control. Household, selected and
        // unknown-scope Sims (npc false) always get the shared grace, so does everyone with the switch off. The NPC value
        // can only shorten the wait: one above the shared grace, a negative one or NaN answers the shared grace.
        public const float kNpcGraceMin = 1f;
        public static float GraceFor(float tunable, float npcTunable, bool npcOn, bool npc)
        {
            float g = GraceMin(tunable);
            if (!npcOn || !npc || !(npcTunable >= 0f)) return g;
            return npcTunable < g ? npcTunable : g;
        }

        // real ms of the grace at normal speed (1 sim-min = 1 s)
        public static int GraceMs(float graceMin) { return (int)(GraceMin(graceMin) * 1000f + 0.5f); }

        public const int kNone = 0, kWould = 1, kExempt = 2, kGo = 3;

        public static int Scope(bool kind, bool human, bool player, bool on, bool hhOn)
        {
            if (!kind) return kNone;
            if (!human) return kExempt;
            if (!on && !hhOn) return kWould;
            if (player) return hhOn ? kGo : kExempt;
            return on ? kGo : kWould;
        }

        // directed: not the Sim's own pick. playerOrder: directed, for a Sim the player controls.
        public static bool Directed(bool hasAction, bool autonomous) { return hasAction && !autonomous; }
        public static bool PlayerOrder(bool hasAction, bool autonomous, bool playerSim) { return Directed(hasAction, autonomous) && playerSim; }

        // A grace that ended because the Sim went away or got an exit reason (the player cancelled, the interaction was
        // interrupted): the fix stops there for every policy. No clip, no near spot, no snap, and no cooldown, so the
        // player's next order to the same goal is a fresh case.
        public static bool GraceCancelled(bool simGone, bool exitReason) { return simGone || exitReason; }

        // After a grace the world is read again: the Sim still fit for the fix and where it was (lot), the target still
        // there and not moved farther than slack from where the goal was read. Else the case is kept.
        public static bool GraceStale(bool simOk, bool targetOk, float targetMoved, float slack) { return !simOk || !targetOk || targetMoved > slack; }

        // A walk of ours that stopped with no exit reason on the Sim failed on the way (a moving blocker): the case cools
        // down, or every autonomy pass would try it again, grace and all. A cancelled walk (exit reason) sets none.
        public static bool StoppedCools(bool walked, bool simGone, bool exitReason) { return !walked && !simGone && !exitReason; }

        // Where a snap may end (every fix that puts a Sim somewhere without a walk): the Sim's own room and level, at most
        // kSnapCap metres away, not a room the player locked against it or one with a privacy situation that holds for it,
        // no Sim and no crib there. A room that cannot be read is refused. Order: the reasons a longer snap of another
        // owner (woohoosnap's way out) may not waive come first.
        public const int kEndOk = 0, kEndUnknown = 1, kEndLevel = 2, kEndLocked = 3, kEndPrivacy = 4, kEndSim = 5, kEndCrib = 6, kEndRoom = 7, kEndFar = 8;
        public const float kSnapCap = 2f, kSnapMaxDy = 1f;
        public static int SnapEnd(bool roomKnown, bool sameRoom, bool sameLevel, float flat, float dy, float cap, bool lockedRoom, bool privacy, bool simThere, bool crib)
        {
            float h = dy < 0f ? -dy : dy;
            if (!roomKnown) return kEndUnknown;
            if (!sameLevel || h > kSnapMaxDy) return kEndLevel;
            if (lockedRoom) return kEndLocked;
            if (privacy) return kEndPrivacy;
            if (simThere) return kEndSim;
            if (crib) return kEndCrib;
            if (!sameRoom) return kEndRoom;
            return flat > (cap < kSnapCap ? cap : kSnapCap) ? kEndFar : kEndOk;
        }

        // A Sim is moved or faded only from its own task (the fade yields; Route.Plan is called from test functions,
        // autonomy probes and other Sims' tasks too).
        public static bool OwnTask(ulong currentTask, ulong simId) { return simId != 0 && currentTask == simId; }

        // The snap back out (blockeduse's BuAfterPlan): the same end rules. Another owner's way out (woohoosnap, pairsnap:
        // their own snap in is longer by design) may be farther or in another room; the Sim, crib, lock, privacy, level
        // and unknown-room tests hold for every owner.
        public static bool SnapOutOk(int end, bool ownRules) { return end == kEndOk || (!ownRules && (end == kEndRoom || end == kEndFar)); }

        public static bool SnapFade(bool simOnScreen, bool fromNearCamera, bool toNearCamera) { return simOnScreen || fromNearCamera || toNearCamera; }
    }
}
