namespace Ts3Fixes
{
    // Game-independent rule of owidlehome (OwIdleHome.cs, docs/903). Self-check: tools/selftest/owidlehome.
    // NRaas Overwatch's StuckCheck queues a "Stationary" reset for a Sim that stood on the same spot with the same (or no)
    // interaction for a sim-day. An NPC idle at home (EA's low-LOD simulation runs no local autonomy off the active lot,
    // docs/659 §1) matches that test without being stuck: the reset destroys it and re-makes it on the same spot, idle again.
    // Only that case is skipped; every other suffix, scope or state keeps Overwatch's reset.
    public static class OwIdleHomeCore
    {
        public const int kReset = 0, kExempt = 1, kSkip = 2;

        // stationary: the ResetTask's suffix is "Stationary" (Unroutable and the rest always reset).
        // atHome: on its own home lot (not the street, not someone else's lot). idle: no interaction and an empty queue.
        // standing: a standing or sitting-on-ground posture with no parent object (not in a bed, chair, car, elevator).
        // safe: EA's IsPointInLotSafelyRoutable at its spot and the room is not hidden. exempt: household, selected or
        // unknown-scope Sim (IsPlayerSim).
        public static int Decide(bool stationary, bool atHome, bool idle, bool standing, bool safe, bool inWorld, bool exempt)
        {
            if (!stationary || !atHome || !idle || !standing || !safe || !inWorld) return kReset;
            return exempt ? kExempt : kSkip;
        }
    }
}
