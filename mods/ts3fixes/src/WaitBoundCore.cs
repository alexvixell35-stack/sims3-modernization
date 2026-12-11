namespace Ts3Fixes
{
    // Rules of waitbound / waitboundhh (docs/889), pure so tools/selftest/waitbound checks them offline.
    // Three EA waits sleep until another Sim's code writes a value, with no cancel test and no cap:
    //   jam leave   JamController.RemoveJammer(Sim, true): `while (state != Playing)` for a jammer in a sweet move, then
    //               `while (state != Exited)` after writing PendingExit. Only the jam update writes those values, and it runs
    //               from animation event 200 of the FIRST listed jammer's state machine.
    //   jam join    JamController.AddJammer: `while (state == ReadyToPlay)`, left by the same update, by an exit reason, or
    //               by EA's own SetToPlaying when one jammer or none is listed.
    //   extinguish  Sim.ExtinguishSim.Run: `while (!beExtinguished.OutfitReady)`, written by a one-shot of the burning Sim's
    //               BeExtinguished.
    // The watcher acts only when EA would wait on: the writer is gone for the grace (FlagWaitCore.Step) or the wait held for
    // its cap. It then writes what the writer would have written, or (jam) drops the dead first entry so the next jammer's
    // events drive the update again.
    public static class WaitBoundCore
    {
        // JamInfo.PlayState values (checked against the enum at patch time)
        public const int kUndefined = 0, kReadyToPlay = 1, kPlaying = 2, kExited = 3, kSweetRequested = 4, kSweetPlaying = 5,
            kPendingExit = 6, kRouting = 7, kWarmingUp = 8, kRequestIdle = 9;

        // the states RemoveJammer's two loops wait in
        public static bool LeaveHeld(int st) { return st == kSweetRequested || st == kSweetPlaying || st == kPendingExit; }

        // what the jam update would write for a waiting leaver (-1: nothing)
        public static int LeaveWrite(int st)
        {
            if (st == kPendingExit) return kExited;
            if (st == kSweetRequested || st == kSweetPlaying) return kPlaying;
            return -1;
        }

        // AddJammer's loop: ReadyToPlay with two or more listed (with fewer EA's own SetToPlaying ends it)
        public static bool JoinHeld(int st, int listed) { return st == kReadyToPlay && listed > 1; }

        // the first listed jammer's state machine loops "Play" (and so sends event 200) only in these states
        public static bool PlayLoopState(int st) { return st == kPlaying || st == kSweetRequested || st == kSweetPlaying || st == kPendingExit; }

        // a listed entry nobody will ever remove: its Sim is gone, or it is past the gig set-up states while its Sim runs
        // something else or plays that instrument in another jam; a Sim inside RemoveJammer is never one (EA nulls its
        // instrument's controller right before the call, so that test does not apply to the loop states)
        public static bool Ghost(bool simLive, bool leaving, bool instrumentPointsHere, bool runsOnInstrument, int st)
        {
            if (leaving) return false;
            if (!simLive) return true;
            if (st == kRouting || st == kWarmingUp || st == kRequestIdle || st == kUndefined) return false;
            if (!runsOnInstrument) return true;   // its Sim runs something else: nobody will remove it
            if (LeaveHeld(st)) return false;      // may be a leaver resumed from a save (its hook frame is not registered)
            return !instrumentPointsHere;         // plays that instrument in another jam
        }

        // does the jam update run? the first entry is no ghost and its machine is in the play loop
        public static bool Drives(bool firstGhost, int firstState) { return !firstGhost && PlayLoopState(firstState); }

        public const int kActNone = 0, kActWrite = 1, kActDropFirst = 2, kActSetPlaying = 3;

        // leave: verdict of FlagWaitCore.Step (kOwnerGone / kCap), the waiter is the first entry, the first entry is a ghost
        public static int LeaveAct(int verdict, bool selfFirst, bool firstGhost)
        {
            if (verdict != FlagWaitCore.kOwnerGone && verdict != FlagWaitCore.kCap) return kActNone;
            if (!selfFirst && firstGhost) return kActDropFirst;
            return kActWrite;
        }

        // join: a waiting joiner that is first plays (EA's SetToPlaying, what its loop does for a lone jammer); behind a
        // ghost the ghost goes; behind another live entry it waits for that one (its own watch, or the cap)
        public static int JoinAct(int verdict, bool selfFirst, bool firstGhost)
        {
            if (verdict != FlagWaitCore.kOwnerGone && verdict != FlagWaitCore.kCap) return kActNone;
            if (!selfFirst && firstGhost) return kActDropFirst;
            if (selfFirst || verdict == FlagWaitCore.kCap) return kActSetPlaying;
            return kActNone;
        }

        // extinguish: held once the extinguisher marked the burning Sim (BeingPutOut) until its outfit is ready
        public static bool ExtinguishHeld(bool found, bool beingPutOut, bool outfitReady) { return found && beingPutOut && !outfitReady; }

        // cap of the extinguish wait in sim minutes: EA's own extinguish time (the timed loop before the wait) plus the margin
        public static float ExtinguishCap(float eaExtinguishMinutes, float marginMinutes)
        {
            if (!(eaExtinguishMinutes > 0f)) eaExtinguishMinutes = 15f;
            if (!(marginMinutes >= 1f)) marginMinutes = 1f;
            return eaExtinguishMinutes + marginMinutes;
        }

        // A watcher task that died without running its finally (the simulator destroys every task at world unload) leaves
        // its "running" flag set: dead when the sim clock went back (another world) or no pass was made for the limit
        // (a live watcher makes one every 30 ticks; the clock stands still while the game is paused)
        public static bool WatcherDead(long now, long lastPass, long limitTicks) { return now < lastPass || now - lastPass > limitTicks; }
        public const long kWatcherLimitTicks = 600;

        public static float JamCap(float minutes) { return minutes >= 1f ? minutes : 1f; }  // NaN and below 1: 1
    }
}
