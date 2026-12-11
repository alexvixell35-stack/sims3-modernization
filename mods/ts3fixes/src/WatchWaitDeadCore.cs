namespace Ts3Fixes
{
    // Rules of watchwaitdead / watchwaitdeadhh (WatchWaitDead.cs), pure so tools/selftest/watchwaitdead checks them offline.
    public static class WatchWaitDeadCore
    {
        // PlayInstrument.DoPlayInstrument after StopPlaying: the performer sleeps while PerformanceFinishedEvent still has
        // listeners (up to LongestWatcherWaitTimeMinutes) and tests no exit reason.
        public static bool InWait(bool instrument, bool playing, bool stopPending, int listeners)
        {
            return instrument && !playing && !stopPending && listeners > 0;
        }

        // A listener that can never take itself off the event: only a watcher's running Run or its Cleanup removes it, so
        // a watcher instance whose Sim is gone or that is no longer in its Sim's queue stays listed. A listener that is not
        // a watcher interaction (unknown code) is in doubt = live.
        public static bool Dead(bool watcher, bool simGone, bool queued)
        {
            if (!watcher) return false;
            return simGone || !queued;
        }

        public const int kNone = 0, kWould = 1, kGo = 2;
        // player = the performer is a household / selected Sim: only with the hh variant, which acts only with the base.
        public static int Scope(bool player, bool on, bool hhOn)
        {
            if (!on) return kWould;
            if (player) return hhOn ? kGo : kNone;
            return kGo;
        }
    }
}
