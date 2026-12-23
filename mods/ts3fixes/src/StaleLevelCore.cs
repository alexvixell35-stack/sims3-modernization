namespace Ts3Fixes
{
    // Game-independent part of stalelevellog (StaleLevel.cs), checked offline by tools/selftest/stalelevel.
    public static class StaleLevelCore
    {
        public const int kPerSim = 3, kEvery = 25, kMaxLines = 120, kEdits = 16;
        public const float kNear = 12f;  // m: a build edit this close (same lot) is named as "near"

        // Which copy of the Sim's location disagrees with the lot location of its position (live):
        //   "script" - EA's native record (Objects.GetLocation) matches live, only GameObject.mLevel / mRoomId lag behind;
        //   "native" - the native record itself holds the old level / room (the script copy mirrors it): the planner starts there;
        //   "both"   - native, script and live all differ;
        //   null     - the cached level / room match live: nothing stale.
        public static string Layer(int cachedLevel, int cachedRoom, int nativeLevel, int nativeRoom, int liveLevel, int liveRoom)
        {
            if (cachedLevel == liveLevel && cachedRoom == liveRoom) return null;
            if (nativeLevel == liveLevel && nativeRoom == liveRoom) return "script";
            if (nativeLevel == cachedLevel && nativeRoom == cachedRoom) return "native";
            return "both";
        }

        // Refresh the engine's record in place (stalelevel / stalelevelhh)? Only for a planner "no goal" answer, only when the
        // engine record itself is stale (layer native or both), only for a Sim standing free (not parented, standing posture)
        // on a valid live location, and only with the switch for its scope (household / selected / unknown = hh). sinceMs:
        // ms since this Sim's last refresh (int.MaxValue = never); one refresh per kRefreshGapMs per Sim, so a record the
        // engine pins again cannot loop.
        public const int kRefreshGapMs = 10000;
        public static bool WantsRefresh(bool noGoal, string layer, bool free, bool liveValid, bool household, bool npcOn, bool hhOn, int sinceMs)
        {
            if (!noGoal || !free || !liveValid || (layer != "native" && layer != "both")) return false;
            if (!(household ? hhOn : npcOn)) return false;
            return sinceMs >= kRefreshGapMs;
        }

        // The first kPerSim lines of a Sim, then every kEvery-th.
        public static bool Due(int n) { return n > 0 && (n <= kPerSim || n % kEvery == 0); }

        // The nearest edit within kNear m on the same lot; -1 if none. dist < 0 = another lot or no edit in that slot.
        public static int Nearest(float[] dist)
        {
            int best = -1;
            for (int i = 0; i < dist.Length; i++)
                if (dist[i] >= 0f && dist[i] <= kNear && (best < 0 || dist[i] < dist[best])) best = i;
            return best;
        }
    }
}
// mutant: ["household refreshed by the NPC switch","if (!(household ? hhOn : npcOn)) return false;","if (!npcOn) return false;"]
// mutant: ["parented Sim refreshed","if (!noGoal || !free || !liveValid ||","if (!noGoal || !liveValid ||"]
// mutant: ["refresh without a gap","return sinceMs >= kRefreshGapMs;","return true;"]
// mutant: ["script copy read as native","if (nativeLevel == liveLevel && nativeRoom == liveRoom) return \"script\";",""]
// mutant: ["far edit named","dist[i] >= 0f && dist[i] <= kNear && (best","dist[i] >= 0f && (best"]
