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
    }
}
