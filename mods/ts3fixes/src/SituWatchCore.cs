namespace Ts3Fixes
{
    // Game-independent rule of the situation state watch (SituWatch.cs, docs/964). Self-check: tools/selftest/situwatch.
    // EA situation states that push a situation interaction with no failure callback (or an empty one) and no alarm of
    // their own advance only when that interaction succeeds. If it fails its test, is cancelled, or its Sim is reset,
    // InteractionQueue calls the (missing) failure callback and the state stays current for good. The watch looks every
    // few sim-minutes: while the state is still current and nothing it pushed is still queued or running, it counts an
    // idle tick; after kNeedTicks idle ticks in a row EA's own next step runs. Any pending interaction resets the count.
    public static class SituWatchCore
    {
        public const int kStop = 0, kWait = 1, kIdle = 2, kAct = 3;
        public const int kNeedTicks = 2;

        // exited: the root situation has exited. current: the watched state is still the root's child. actorGone: the key
        // Sim (worker, cop, every wagoner) is gone, which EA's OnParticipantDeleted handles. pending: situation interactions
        // of the state (and the continuations that carry its callbacks) still queued or running. idle: idle ticks so far.
        // goneExits: EA's own rule exits the situation once its key Sims are all gone (WelcomeWagonSituation.OnParticipantDeleted
        // exits when Wagon is empty); a saved state whose Sims were already gone at load never gets that call, so it acts at once.
        public static int Decide(bool exited, bool current, bool actorGone, int pending, int idle)
        {
            return Decide(exited, current, actorGone, false, pending, idle);
        }

        public static int Decide(bool exited, bool current, bool actorGone, bool goneExits, int pending, int idle)
        {
            if (exited || !current) return kStop;
            if (actorGone) return goneExits ? kAct : kStop;
            if (pending > 0) return kWait;
            return idle + 1 >= kNeedTicks ? kAct : kIdle;
        }

        // household rule: a decision to act is dropped when a live key Sim is household, selected or of unknown scope
        public static int Guard(int d, bool keySimIsPlayer) { return d == kAct && keySimIsPlayer ? kStop : d; }

        public static string Name(int d)
        {
            switch (d)
            {
                case kStop: return "stop";
                case kWait: return "wait";
                case kIdle: return "idle";
                case kAct: return "act";
            }
            return "?";
        }
    }
}
