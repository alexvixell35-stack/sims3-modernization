using System;

// mutant: ["mover on the lot teleported","hasLot && !onLot","hasLot"]
// mutant: ["teleport out of a rabbit hole"," && !inRabbitHole",""]
// mutant: ["dying Sim teleported"," && !dying",""]
// mutant: ["second teleport queued"," && !teleportQueued",""]
// mutant: ["fading Sim teleported"," && !fading",""]
// mutant: ["near limit below 5 m","Math.Max(tuned, kMinNearMeters)","tuned"]
// mutant: ["mover at the near limit not arrived","distanceToLot <= nearLimit","distanceToLot < nearLimit"]
// mutant: ["PlaceSimHelper fade not EA's"," || declaringType == \"PlaceSimHelper\"",""]
// mutant: ["watchdog arrival without a mover","if (!arrivalLeaf || !hasMover) return 0;","if (!arrivalLeaf) return 0;"]
// mutant: ["lot move ends offscreen","toNpcLot && !hasLot ? 2 : 1","toNpcLot ? 2 : 1"]
// mutant: ["watchdog limit below EA's longest walk","Math.Max(tuned, kEaLongestWalkMinutes + kWaveMarginMinutes)","tuned"]
// mutant: ["watchdog limit without the wave stage","kEaLongestWalkMinutes + kWaveMarginMinutes)","kEaLongestWalkMinutes)"]
// mutant: ["Exit in progress finished at once","!listed || exitSeenBefore ? 2 : 0","2"]
// mutant: ["move at the limit ended","aliveMinutes > limitMinutes","aliveMinutes >= limitMinutes"]
// mutant: ["moving flag kept by the move itself","isMovingSituation && !isSelf && !exited","isMovingSituation && !exited"]
// mutant: ["guard exits an exited move","return !returned && !exited;","return !returned;"]
namespace Ts3Fixes
{
    // Game-independent rules of the household-move hang fixes (MoveHang.cs, docs/2048). The household gate is
    // FamilyFixCore.Applies. Self-check: tools/selftest/movehang.
    public static class MoveHangCore
    {
        // EA's longest group-walk timeout: GoHereWithSituation.kMinutesToTimeout (60) x kMinutesToTimeoutMummyMultiplier (3)
        // when a horse, a mummy or a swim walk is in the group (TimeoutTimerCallback :1977-1981).
        public const float kEaLongestWalkMinutes = 180f;
        // the wave stage before the walk (ActiveSimsMovingToNPCLot: one TurnAndWave per mover) plus the walk's start (kMinutesToStart 60)
        public const float kWaveMarginMinutes = 60f;

        // ---- movefinish: arrival sweep (MovingSituation.CleanUp) ----
        // A mover gets EA's GoHereWith timeout teleport to the lot's mailbox when the move has a lot, the Sim is not on it,
        // not in a rabbit hole, not dying, has no teleport queued and is not being faded out by EA (destroy, or a GoHereWith
        // failure's own teleport or safe spot). EA's CleanUp ends the move wherever the Sims stand.
        public static bool Teleport(bool hasLot, bool onLot, bool inRabbitHole, bool dying, bool teleportQueued, bool fading)
        {
            return hasLot && !onLot && !inRabbitHole && !dying && !teleportQueued && !fading;
        }

        // A mover this close to the lot (Lot.GetDistanceToLotBoundary, metres) has arrived for the sweep: a follower that
        // stands just past the lot line at a normal arrival keeps its place. The tuning never goes below 5 m.
        public const float kMinNearMeters = 5f;
        public static float NearLimit(float tuned) { return Math.Max(tuned, kMinNearMeters); }
        public static bool NearLot(float distanceToLot, float nearLimit) { return distanceToLot <= nearLimit; }

        // EA's fade-out callbacks that end with the Sim gone or moved by EA (GameObject.FadeOut :3090-3108 puts the callback
        // on a Global alarm the Sim owns): GameObject.DestroyObjectOnFadeOutCallBack (to the bin, off-screen, leaving the
        // world), GoHereWithSituation's GoHereFailureHelper / PlaceSimHelper Callback (its own teleport, its safe spot).
        public static bool FadeCallback(string method, string declaringType)
        {
            return method == "DestroyObjectOnFadeOutCallBack"
                || (method == "Callback" && (declaringType == "GoHereFailureHelper" || declaringType == "PlaceSimHelper"));
        }

        // How the watchdog ends a live move: the leaf state's own arrival, the callback EA's walk runs on completion and on
        // failure (1 = ReachedLot, 2 = ReachedOffscreen for a move to an NPC lot with no lot), so Lot.MoveIn, the buffs, the
        // old lot's cleanup and the fade to the bin still happen; 0 = EA's Exit() (no child state with an arrival, or no
        // mover to pass it).
        public static int WatchEnd(bool arrivalLeaf, bool toNpcLot, bool hasLot, bool hasMover)
        {
            if (!arrivalLeaf || !hasMover) return 0;
            return toNpcLot && !hasLot ? 2 : 1;
        }

        // ---- movefinish: watchdog ----
        // The limit in force, in sim-minutes: never at or below EA's longest walk timeout plus the wave stage, so a group EA
        // still walks (or would still teleport itself) is EA's.
        public static float Limit(float tuned)
        {
            return Math.Max(tuned, kEaLongestWalkMinutes + kWaveMarginMinutes);
        }

        // 0 = leave it, 1 = EA's Exit() (alive past the limit), 2 = the root CleanUp body (exited, never cleaned up). An exited
        // move still in Situation.sAllSituations is finished on the second pass that sees it, so an Exit in progress is never
        // touched; one the load dropped from that list (Situation.PostLoad :177-180) is finished at once.
        public static int Watch(bool exited, bool listed, bool exitSeenBefore, float aliveMinutes, float limitMinutes)
        {
            if (exited) return !listed || exitSeenBefore ? 2 : 0;
            return aliveMinutes > limitMinutes ? 1 : 0;
        }

        // ---- moveflagkeep ----
        // After a MovingSituation's CleanUp the moving flag stays set while another live one exists (EA: always false, :385).
        public static bool OtherLive(bool isMovingSituation, bool isSelf, bool exited)
        {
            return isMovingSituation && !isSelf && !exited;
        }

        // ---- movereachguard ----
        // After an arrival or wave callback: EA's Exit() when the callback did not return normally and the move has not exited.
        public static bool GuardExit(bool returned, bool exited)
        {
            return !returned && !exited;
        }
    }
}
