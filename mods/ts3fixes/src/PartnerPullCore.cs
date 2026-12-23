namespace Ts3Fixes
{
    // Game-independent rules of partnerpull (PartnerPull.cs, docs/686 §21). Offline self-check: tools/selftest/partnerpull.
    public static class PartnerPullCore
    {
        // what a waiter's partner looks like at a pass
        public const int kWaitGrace = 0, kPull = 1, kKeepPlayer = 2, kKeepBusy = 3, kKeepRank = 4, kKeepTrip = 5, kKeepSocial = 6;
        // the kinds of wait
        public const int kReadToSleep = 0, kSocial = 1;
        public const float kGraceMinutes = 1f;  // a hand-off quicker than this is left alone

        // One waiter whose linked half is queued (not running) on the partner. `headAuto`: the partner's head was queued by
        // autonomy; `aheadAuto`: every entry between the head and the linked half was too. `headBusy`: the head cannot be
        // cancelled now (not cancellable by the player, must run, a posture transition on the partner, the head is linked
        // to the waiter itself). `headTrip`: the head takes the partner to another lot (go to lot, visit, go home, any
        // interaction on a Lot). `headSocial`: the head is a social (the partner is in a conversation). `rankCmp`: the linked half's priority compared with the head's (< 0: lower).
        public static int Step(float waitedMinutes, bool headAuto, bool aheadAuto, bool headBusy, bool headTrip, bool headSocial, int rankCmp)
        {
            if (waitedMinutes < kGraceMinutes) return kWaitGrace;
            if (!headAuto || !aheadAuto) return kKeepPlayer;  // never a player's action, never jump the player's queue
            if (headTrip) return kKeepTrip;  // never cut a trip short
            if (headSocial) return kKeepSocial;  // never break into another conversation
            if (headBusy) return kKeepBusy;
            if (rankCmp < 0) return kKeepRank;  // the head outranks the waiter's half (EA would not interrupt it either)
            return kPull;
        }

        // Household rule (PlayerSims.cs, docs/249): a pull ends the partner's head, and a linked head ends its other half
        // too, so the case is kept when the partner or the Sim linked to the head is a household, selected or unknown-scope
        // Sim (IsPlayerSim), unless partnerpullhh is on. The waiter is not acted on and is not checked.
        public static bool Exempt(bool partnerPlayer, bool headLinkPlayer, bool hhOn) { return !hhOn && (partnerPlayer || headLinkPlayer); }

        // Off = compare mode: the case is counted, nothing is done.
        public static bool Act(bool on) { return on; }

        // partnerpullidle (default off): a pass finds its waits by looking at every Sim's current interaction, so there is
        // no cheaper sign that nothing waits. With no wait open, a pass only looks for new ones: with the switch on, only
        // every kIdleEvery-th fire does (1 sim-minute instead of 0.5). A wait is then first seen, and so pulled, at most
        // one skipped fire (0.5 sim-minute) later. With a wait open every fire runs, so the grace is timed as before.
        public const int kIdleEvery = 2;
        public static bool Scan(bool idleOn, int openWaits, int fire) { return !idleOn || openWaits > 0 || fire % kIdleEvery == 0; }
    }
}
