namespace Ts3Fixes
{
    // Rules of flagwait / flagwaithh (docs/939 §5), pure so tools/selftest/kids checks them offline.
    // A Sim's interaction sleeps until a field flips that something else flips: a partner Sim's interaction, an alarm or an
    // animation event. The watcher reads the field while the interaction runs and acts only when EA would wait forever:
    //   owner gone  the site has an owner test and the owner stopped for the whole grace (as penwait, PenWaitCore.Step);
    //   cap         the field held for the site's hard cap since it was first seen held (a long ceiling; 0 = none).
    // While the field does not hold (EA's loop would end or never start) nothing is counted and nothing happens.
    public static class FlagWaitCore
    {
        public const int kWait = 0, kDone = 1, kOwnerGone = 2, kCap = 3;

        public static int Step(bool held, bool ownerKnown, bool ownerRuns, long now, long graceTicks, long capTicks, ref long missingSince, ref long heldSince)
        {
            if (!held) { missingSince = -1; heldSince = -1; return kDone; }
            if (heldSince < 0) heldSince = now;
            if (ownerKnown && PenWaitCore.Step(true, ownerRuns, now, graceTicks, ref missingSince) == PenWaitCore.kOwnerGone) return kOwnerGone;
            if (capTicks > 0 && now - heldSince >= capTicks) return kCap;
            return kWait;
        }

        // PlayPingPong: only person B waits on mSimYCanExit; B knows its master (mSimX) and is not it
        public static bool PingPongWaiter(bool hasMaster, bool masterIsSelf) { return hasMaster && !masterIsSelf; }
    }
}
