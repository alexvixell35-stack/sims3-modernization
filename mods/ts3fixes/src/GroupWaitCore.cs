namespace Ts3Fixes
{
    // Rules of groupwaitbound / groupwaitboundhh (docs/602), pure so tools/selftest/groupwait checks them offline.
    // A GoHereWithSituation leader waits for its followers; EA's only bound is the situation's 60 sim-min timeout alarm.
    public static class GroupWaitCore
    {
        public const int kDone = 0, kWait = 1, kOverdue = 2, kCap = 3;

        // a follower counts as dead only after it was gone on every pass for the whole grace
        public static bool DropFollower(bool gone, long now, long grace, ref long goneSince)
        {
            if (!gone) { goneSince = -1; return false; }
            if (goneSince < 0) goneSince = now;
            return now - goneSince >= grace;
        }

        // a condition (leader gone, situation ended under a running follower) acts only after it held on every pass for the grace
        public static bool HeldFor(bool cond, long now, long grace, ref long from)
        {
            if (!cond) { from = -1; return false; }
            if (from < 0) from = now;
            return now - from >= grace;
        }

        // EA's own limit (TimeoutTimerCallback): kMinutesToTimeout, times the mummy multiplier for mummy / horse / swim groups
        public static float EaTimeout(float minutes, float mult, bool slow) { return slow ? minutes * mult : minutes; }

        // kOverdue: EA's stamp is older than EA's limit plus the slack, so EA's alarm should have ended the situation and did not;
        // kCap: the leader has waited for the hard ceiling since first seen (the stamp kept being reset). 0 cap = none.
        public static int Step(bool running, long sinceStamp, long eaTimeout, long slack, long now, long firstSeen, long cap)
        {
            if (!running) return kDone;
            if (eaTimeout > 0 && sinceStamp >= eaTimeout + slack) return kOverdue;
            if (cap > 0 && now - firstSeen >= cap) return kCap;
            return kWait;
        }

        // the child state counts interactions it pushed (mInteractionsLeft) and waits for their callbacks; when the count is
        // positive and none of them is in any queue any more, no callback can come. Cleared only after the grace.
        public static bool ClearCount(int left, int inQueues, long now, long grace, ref long since)
        {
            if (left <= 0 || inQueues > 0) { since = -1; return false; }
            if (since < 0) since = now;
            return now - since >= grace;
        }

        // a group with a household or selected Sim in it (leader, owner or follower) is the player's: only the hh switch
        public static bool InScope(bool playerInGroup, bool on, bool hhOn) { return playerInGroup ? (on && hhOn) : on; }
    }
}
