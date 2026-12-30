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
        // mutant: ["rhexitshare: gap ceiling raised", "public const float kMaxGap = 5f;", "public const float kMaxGap = 50f;"]
        public const float kMaxGap = 5f;
        // mutant: ["rhexitshare: our wait outlives the game's 15 minutes", "public const float kGiveUpMinutes = 15f;", "public const float kGiveUpMinutes = 30f;"]
        public const float kGiveUpMinutes = 15f;  // the game's own age for an exit slot reservation (GetExitSlot)

        // Household, selected and unknown-scope Sims (isPlayerSim) are teleported onto a held slot (SetPosition): only with the hh switch (docs/1024).
        // mutant: ["rhexitshare: household Sims teleported without the hh switch", "return hhSwitchOn || !isPlayerSim;", "return true;"]
        // mutant: ["rhexitshare: hh switch ignored", "return hhSwitchOn || !isPlayerSim;", "return !isPlayerSim;"]
        public static bool Scope(bool hhSwitchOn, bool isPlayerSim) { return hhSwitchOn || !isPlayerSim; }

        // allHeld: every exit slot of the kind (standing or mounted) is reserved when the Sim asks.
        public static int Exit(bool on, bool allHeld, bool mounted, bool simKnown, bool simScope, bool simPlain)
        {
            // mutant: ["rhexitshare: shares while a slot is free", "if (!allHeld) return kNone;", "if (false) return kNone;"]
            // mutant: ["rhexitshare: acts with the switch off", "if (!on) return kWould;", "if (false) return kWould;"]
            // mutant: ["rhexitshare: a mounted exit shares", "if (mounted || !simKnown || !simPlain) return kKeep;", "if (!simKnown || !simPlain) return kKeep;"]
            // mutant: ["rhexitshare: an unknown Sim shares", "if (mounted || !simKnown || !simPlain) return kKeep;", "if (mounted || !simPlain) return kKeep;"]
            // mutant: ["rhexitshare: a horse, rider, carrier or toddler shares", "if (mounted || !simKnown || !simPlain) return kKeep;", "if (mounted || !simKnown) return kKeep;"]
            // mutant: ["rhexitshare: an out-of-scope Sim shares", "return simScope ? kGo : kExempt;", "return kGo;"]
            if (!allHeld) return kNone;
            if (!on) return kWould;
            if (mounted || !simKnown || !simPlain) return kKeep;
            return simScope ? kGo : kExempt;
        }

        // The tunable, clamped to 0..kMaxGap (NaN or negative = 0 is allowed: Sims come out together).
        public static float Gap(float tunable)
        {
            // mutant: ["rhexitshare: NaN gap passed through", "if (float.IsNaN(tunable) || tunable < 0f) return 0f;", "if (tunable < 0f) return 0f;"]
            // mutant: ["rhexitshare: negative gap passed through", "if (float.IsNaN(tunable) || tunable < 0f) return 0f;", "if (float.IsNaN(tunable)) return 0f;"]
            // mutant: ["rhexitshare: gap not held at its ceiling", "return tunable > kMaxGap ? kMaxGap : tunable;", "return tunable;"]
            if (float.IsNaN(tunable) || tunable < 0f) return 0f;
            return tunable > kMaxGap ? kMaxGap : tunable;
        }

        // The held slot to share: the one whose last Sim came out longest ago (0 = no grant seen: the oldest). -1: none.
        public static int Pick(long[] lastGrant)
        {
            int best = -1;
            for (int i = 0; i < lastGrant.Length; i++)
                // mutant: ["rhexitshare: the slot given last is shared", "lastGrant[i] < lastGrant[best]", "lastGrant[i] > lastGrant[best]"]
                // mutant: ["rhexitshare: ties go to the last slot", "lastGrant[i] < lastGrant[best]", "lastGrant[i] <= lastGrant[best]"]
                if (best < 0 || lastGrant[i] < lastGrant[best]) best = i;
            return best;
        }

        // The slot's last Sim came out gapTicks ago or more (or none seen).
        public static bool Ready(long lastGrant, long now, long gapTicks)
        {
            // mutant: ["rhexitshare: a slot never given waits the gap", "return lastGrant <= 0 || now - lastGrant >= gapTicks;", "return now - lastGrant >= gapTicks;"]
            // mutant: ["rhexitshare: ready one tick late", "now - lastGrant >= gapTicks;", "now - lastGrant > gapTicks;"]
            // mutant: ["rhexitshare: no gap between two Sims", "now - lastGrant >= gapTicks;", "true;"]
            return lastGrant <= 0 || now - lastGrant >= gapTicks;
        }

        // mutant: ["rhexitshare: gives up at 15 minutes itself", "return waitedMinutes > kGiveUpMinutes;", "return waitedMinutes >= kGiveUpMinutes;"]
        // mutant: ["rhexitshare: never gives up", "return waitedMinutes > kGiveUpMinutes;", "return false;"]
        public static bool GiveUp(float waitedMinutes) { return waitedMinutes > kGiveUpMinutes; }

        public static int Tenths(float minutes) { return minutes <= 0f ? 0 : (int)(minutes * 10f + 0.5f); }
    }
}
