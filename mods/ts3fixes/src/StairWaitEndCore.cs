namespace Ts3Fixes
{
    // Game-independent rules of stairwaitend's household twin stairwaitendhh (StairDup82.cs, docs/612 §2,
    // docs/handoff/household-on-1215.md). Offline selftest: tools/selftest/stairwaitend.
    public static class StairWaitEndCore
    {
        // mutant: ["household test dropped", "if (!baseOn || !sleeping || !householdExempt) return kNone;", "if (!baseOn || !sleeping) return kNone;"]
        // mutant: ["base switch ignored", "if (!baseOn || !sleeping || !householdExempt) return kNone;", "if (!sleeping || !householdExempt) return kNone;"]
        // mutant: ["awake Sim passed", "if (!baseOn || !sleeping || !householdExempt) return kNone;", "if (!baseOn || !householdExempt) return kNone;"]
        // mutant: ["wait not long enough", "if (waitedMinutes < Clamp(minutes)) return kNone;", "if (waitedMinutes < 0f) return kNone;"]
        // mutant: ["twin off acts", "return hhOn ? kPass : kWould;", "return kPass;"]
        // mutant: ["clamp dropped", "return minutes < 1f ? 1f : minutes;", "return minutes;"]
        public const int kNone = 0, kWould = 1, kPass = 2;

        // A household, selected or unknown-scope Sim still asleep in a stair wait: once it has waited `minutes`, the
        // game's ignore-obstacles timer lets the stair walk go on through what blocks it (kPass). Never the reset of the
        // NPC deadline, never an end of the wait: EA's wait goes on after the pass. Acts only with stairwaitend on (the
        // twin's base); twin off = kWould (counted, nothing changed). Not household = kNone (stairwaitend's own rule).
        public static int HhPass(bool baseOn, bool hhOn, bool sleeping, bool householdExempt, float waitedMinutes, float minutes)
        {
            if (!baseOn || !sleeping || !householdExempt) return kNone;
            if (waitedMinutes < Clamp(minutes)) return kNone;
            return hhOn ? kPass : kWould;
        }

        // The tunable read at arm time: at least one sim-minute (a 0 or negative tuning must not fire every tick)
        public static float Clamp(float minutes)
        {
            return minutes < 1f ? 1f : minutes;
        }
    }
}
