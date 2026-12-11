namespace Ts3Fixes
{
    // Rules of penwait / penwaithh (docs/939 §2), pure so tools/selftest/kids checks them offline.
    // A toddler in a playpen or walker waits on a field another Sim's interaction sets and clears (a pick-up flag, the
    // outside Sim's play flag, the playmate's sync flag). EA clears it only at the end of that Sim's Run, never in a
    // Cleanup, so a reset or a throw there leaves the field set: the toddler's wait never ends and the field is saved.
    //   Step   one pass of the toddler's wait: EA's condition first (false = done, exactly as EA); then the owner test:
    //          the Sim that set the field no longer runs the interaction that clears it for kGraceTicks in a row = gone.
    //          No cap and no cancel exit: while the owner runs, the toddler waits as long as EA lets it.
    //   Spin   WalkerClassic.TakeOut's `do { route; CancelAll } while (busy || queued)` has no yield of its own: the first
    //          kSpinPasses passes run as EA's, later passes yield one tick and end at the cap (EA: forever).
    public static class PenWaitCore
    {
        public const int kWait = 0, kDone = 1, kOwnerGone = 2;
        public const int kSpinPasses = 100;

        // held: EA's wait condition. ownerRuns: the setter still runs its interaction. missingSince: tick the owner was first
        // seen missing (-1 = not missing). Returns the verdict and the updated missingSince.
        public static int Step(bool held, bool ownerRuns, long now, long graceTicks, ref long missingSince)
        {
            if (!held) { missingSince = -1; return kDone; }
            if (ownerRuns) { missingSince = -1; return kWait; }
            if (missingSince < 0) { missingSince = now; return graceTicks <= 0 ? kOwnerGone : kWait; }
            return now - missingSince >= graceTicks ? kOwnerGone : kWait;
        }

        // walker take-out loop: yield after the EA passes; stop at the cap
        public static bool SpinYield(int pass) { return pass > kSpinPasses; }
        public static bool SpinCap(int pass, long waited, long cap) { return pass > kSpinPasses && cap > 0 && waited >= cap; }

        // the playmate is the master of a PlaySocial pair only while it is not in the slave wait itself (both waiting = a
        // stale sync flag: nobody runs the play loop)
        public static bool SocialOwnerRuns(bool registered, bool registeredCurrent, bool otherInPlaySocial, bool otherWaiting)
        {
            if (registered) return registeredCurrent;
            return otherInPlaySocial && !otherWaiting;
        }
    }
}
