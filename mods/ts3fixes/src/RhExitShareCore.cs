namespace Ts3Fixes
{
    // Game-independent rules of rhexitshare (RhExitShare.cs, docs/686 §50): which Sim leaving a rabbit hole may come out
    // through an exit slot another Sim is still using, and when. Selftest tools/selftest/rhexitshare.
    public static class RhExitShareCore
    {
        public const int kNone = 0;    // a free exit slot: the game's pick, nothing changed
        public const int kGo = 1;      // every exit slot held: this Sim shares one (after the gap)
        public const int kWould = 2;   // switch off: counted only
        public const int kExempt = 3;  // the Sim is out of scope (household / selected without rhexitsharehh)
        public const int kKeep = 4;    // mounted exit, horse, rider, carrier, toddler or no Sim known: the game's wait

        public const float kDefaultGap = 1f;      // sim-minutes between two Sims coming out of one exit slot
        public const float kMaxGap = 5f;
        public const float kGiveUpMinutes = 15f;  // the game's own age for an exit slot reservation (GetExitSlot)

        // Household, selected and unknown-scope Sims (isPlayerSim) are teleported onto a held slot (SetPosition): only with the hh switch (docs/1024).
        public static bool Scope(bool hhSwitchOn, bool isPlayerSim) { return hhSwitchOn || !isPlayerSim; }

        // allHeld: every exit slot of the kind (standing or mounted) is reserved when the Sim asks.
        public static int Exit(bool on, bool allHeld, bool mounted, bool simKnown, bool simScope, bool simPlain)
        {
            if (!allHeld) return kNone;
            if (!on) return kWould;
            if (mounted || !simKnown || !simPlain) return kKeep;
            return simScope ? kGo : kExempt;
        }

        // The tunable, clamped to 0..kMaxGap (NaN or negative = 0 is allowed: Sims come out together).
        public static float Gap(float tunable)
        {
            if (float.IsNaN(tunable) || tunable < 0f) return 0f;
            return tunable > kMaxGap ? kMaxGap : tunable;
        }

        // The held slot to share: the one whose last Sim came out longest ago (0 = no grant seen: the oldest). -1: none.
        public static int Pick(long[] lastGrant)
        {
            int best = -1;
            for (int i = 0; i < lastGrant.Length; i++)
                if (best < 0 || lastGrant[i] < lastGrant[best]) best = i;
            return best;
        }

        // A grant later than now is from a world left before an earlier save was loaded: none (docs/12236).
        public static long Grant(long stamp, long now) { return stamp > now ? 0L : stamp; }

        // The slot's last Sim came out gapTicks ago or more (or none seen).
        public static bool Ready(long lastGrant, long now, long gapTicks)
        {
            return lastGrant <= 0 || now - lastGrant >= gapTicks;
        }

        public static bool GiveUp(float waitedMinutes) { return waitedMinutes > kGiveUpMinutes; }

        public static int Tenths(float minutes) { return minutes <= 0f ? 0 : (int)(minutes * 10f + 0.5f); }
    }
}
