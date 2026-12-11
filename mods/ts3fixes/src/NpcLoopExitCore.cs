namespace Ts3Fixes
{
    // Pure rules of npcloopexit and posturecastguard (docs/719); no game types, so tools/selftest/npcloopexit compiles them
    // alone.
    internal static class NpcLoopExitCore
    {
        // EA's 3 sim-hour exit at InteractionInstance.UpdateLoop without its local-autonomy term: autonomous (flag or priority
        // level at most Autonomous), the tuning's tradeoff has FunExit or StressExit, and more than the timeout since
        // InteractionStartedAt. True when only the local-autonomy flag stands between the loop and EA's exit.
        internal static bool EaTimeoutDue(bool autonomous, int prioLevel, int autonomousLevel, bool funExit, bool stressExit, double elapsedH, double timeoutH)
        {
            return (autonomous || prioLevel <= autonomousLevel) && (funExit || stressExit) && elapsedH > timeoutH;
        }

        internal const int kEa = 0, kRefresh = 1, kExempt = 2;

        // npcloopexit: the stale flag is re-read (EA's own getter) only when EA's exit is otherwise due and the flag says
        // local. Household / selected / unknown-scope Sims keep EA's flag (EA's getter calls them on screen anyway).
        internal static int Decide(bool due, bool flagLocal, bool player, bool on)
        {
            if (!due || !flagLocal || !on) return kEa;
            return player ? kExempt : kRefresh;
        }

        // npcstallend diagnostic: why EA's 3 h exit did not end a loop that npcstallend cut. Codes 0..7, counter base + code.
        internal const int kWhyNoTuning = 0, kWhyPriority = 1, kWhyNoExit = 2, kWhyYoung = 3, kWhyOnScreen = 4, kWhyStale = 5, kWhyFlagOff = 6;
        internal static int Why(bool hasTuning, bool autonomous, int prioLevel, int autonomousLevel, bool funExit, bool stressExit,
            double elapsedH, double timeoutH, bool flagLocal, bool localNow)
        {
            if (!hasTuning) return kWhyNoTuning;
            if (!autonomous && prioLevel > autonomousLevel) return kWhyPriority;
            if (!funExit && !stressExit) return kWhyNoExit;
            if (!(elapsedH > timeoutH)) return kWhyYoung;
            if (!flagLocal) return kWhyFlagOff;  // EA's test passes: the loop never reaches UpdateLoop's exit (no DoLoop)
            return localNow ? kWhyOnScreen : kWhyStale;
        }

        static readonly string[] sWhy = { "no tuning", "priority above Autonomous", "no FunExit/StressExit", "under the timeout",
            "local autonomy now (on screen)", "stale local-autonomy flag", "flag off (loop skips UpdateLoop)" };
        internal static string WhyName(int why) { return why >= 0 && why < sWhy.Length ? sWhy[why] : "?"; }

        // ---- posturecastguard -------------------------------------------------------------------------------------------
        // A sitting-only branch EA reaches with Satisfies(Sitting) and then casts to SittingPosture: the cast is null for a
        // posture that satisfies Sitting but is not a SittingPosture (pool bar, balloon, cat condo, pet surface).
        internal static bool SeatCase(bool sitting, bool isSittingPosture) { return sitting && !isSittingPosture; }

        // AlienUtils.RestoreBrainPower.Run tests Relaxing, then Lounging, then Sitting: the cast is reached only after both fail.
        internal static bool BrainCase(bool relaxing, bool lounging, bool sitting, bool isSittingPosture)
        {
            return !relaxing && !lounging && SeatCase(sitting, isSittingPosture);
        }

        internal const int kGuard = 1;
        // Guard (EA's nearest branch) when the case is seen and the switch is on; household / selected only with the hh switch.
        internal static int Scope(bool caseSeen, bool player, bool on, bool hh)
        {
            if (!caseSeen || !on) return kEa;
            return player && !hh ? kExempt : kGuard;
        }

        // ---- npcstallendlog (docs/719 §9): npcstallend's cancel step log, log only -------------------------------------
        // EA's InteractionQueue.CancelNthInteraction for a head it cancels: a running head with the head lock held or a
        // posture transition open only gets the exit reason (deferred: the loop must see it); otherwise the instance is
        // removed from the queue at once (its Cleanup runs, the running task is not told).
        internal const int kCancelDeferred = 0, kCancelRemoved = 1, kCancelNotQueued = 2;
        internal static int CancelPath(bool queued, bool running, bool headLocked, bool transitionOpen)
        {
            if (!queued && !running) return kCancelNotQueued;
            return running && (headLocked || transitionOpen) ? kCancelDeferred : kCancelRemoved;
        }

        // ExitReason.Default = ~(MaxSkillPointsReached | PlayIdle | ObjectStateChanged | MidRoutePushRequested | Replan): the
        // mask DoLoop(ExitReason.Default) and WaitForExitReason(.., Default) test. True when a loop with that mask ends on it.
        internal const int kExitDefault = ~(0x4000 | 0x20000 | 0x40000 | 0x100000 | 0x400000);
        internal static bool LoopSees(int simExitReason) { return (simExitReason & kExitDefault) != 0; }

        // Verdict after the follow-up minutes: took (the cancelled instance left the head), still there with the exit reason
        // still set (the running code does not test it), still there with it cleared (something cleared it), or waiting.
        internal const int kStepWait = 0, kStepTook = 1, kStepStuckSet = 2, kStepStuckCleared = 3;
        internal static int StepVerdict(bool sameHead, double minutes, double limitMinutes, int simExitReason)
        {
            if (!sameHead) return kStepTook;
            if (minutes < limitMinutes) return kStepWait;
            return LoopSees(simExitReason) ? kStepStuckSet : kStepStuckCleared;
        }

        // The minute log keeps a token only when it differs from the last one kept; at most `cap` tokens.
        internal static bool KeepToken(string last, string now, int kept, int cap)
        {
            return kept < cap && now != null && now != last;
        }

        // ---- npcstallendlog late follow (docs/719 §10): where EA's Run is after the loop, and when the instance leaves ----
        // AthleticGameObject.WorkOut.Run: StandardEntry, outfit wait, enter state, mWorkoutStartTime set, DoLoop,
        // WorkoutFinished (mWorkoutStartTime back to 0), Target.RequestWorkOutExit (a yielding state request with no exit
        // test), StandardExit. mAnimLoopCounter counts WorkOutLoop's animation switches, so "entered, not started, switched
        // at least once" is the exit request and not the entry.
        internal static string WorkOutPhase(bool entered, bool started, int switches, bool exitCalled)
        {
            if (exitCalled) return "exiting";
            if (!entered) return "pre";
            if (started) return "loop";
            return switches > 0 ? "exitanim" : "enter";
        }

        // PlayInstrument.DoPlayInstrument: mPlaying = true, StartPlaying (mStopShouldBeCalled = true; a jam's AddJammer wait),
        // DoPlayLoop, mPlaying = false, StopPlaying (a jam's JamController.RemoveJammer waits, then mStopShouldBeCalled = false),
        // PerformanceFinishedEvent, then the wait for the watchers (while the event still has listeners, up to
        // LongestWatcherWaitTimeMinutes), FinishPlayingAndExitStateMachine. None of the steps after the loop tests an exit reason.
        internal static string InstrumentPhase(bool playing, bool stopPending, int listeners)
        {
            if (playing) return stopPending ? "play" : "start";
            if (stopPending) return "stopwait";
            return listeners > 0 ? "watcherwait" : "idle";
        }

        // After the 10 sim-minute verdict the record is followed until the instance leaves the head or the cap (the
        // watchdog's sim-day) is reached.
        internal const int kLateWait = 0, kLateLeft = 1, kLateStill = 2;
        internal static int LateVerdict(bool sameHead, double minutes, double capMinutes)
        {
            if (!sameHead) return kLateLeft;
            return minutes < capMinutes ? kLateWait : kLateStill;
        }
    }
}
