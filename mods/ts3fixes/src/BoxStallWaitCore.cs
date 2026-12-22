namespace Ts3Fixes
{
    // boxstallwait (docs/987 §5): the game-independent rule, shared with tools/selftest/boxstallwait.
    // A Sim putting a horse into a box stall (BoxStall+PutHorseIn) or letting one out (BoxStall+LetHorseOut) queues the
    // horse's Enter / Exit and then idles until that instance leaves the horse's queue, with no timeout. The pass decides,
    // once a sim-minute per waiting Sim, what to do.
    public static class BoxStallWaitCore
    {
        public const int kWait = 0, kEndCap = 1, kEndGone = 2, kLeftHousehold = 3;

        // started: the horse's queued Enter / Exit was first seen this many sim-minutes ago (-1 = not seen yet: the Sim is
        // still walking or animating, nothing to do); horseGone: the horse found earlier is destroyed or its queue disposed;
        // exempt: household / selected / unknown-scope actor; on / hhOn: boxstallwait / boxstallwaithh; cap: minutes.
        public static int Decide(float waitedMinutes, bool horseGone, bool exempt, bool on, bool hhOn, float cap)
        {
            if (!on && !hhOn) return kWait;
            bool scoped = !exempt || hhOn;
            if (horseGone) return kEndGone;  // a crash guard (the loop would read a null queue): every scope
            if (waitedMinutes < 0f || waitedMinutes < cap) return kWait;
            return scoped ? kEndCap : kLeftHousehold;
        }
    }
}
