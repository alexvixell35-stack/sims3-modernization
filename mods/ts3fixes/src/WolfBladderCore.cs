namespace Ts3Fixes
{
    // Game-independent rule of WolfBladder.cs (docs/2178). Self-check: tools/selftest/wolfbladder.
    public static class WolfBladderCore
    {
        // Who gets the fix: household Sims under the hh switch, everyone else under the base switch.
        public static bool Want(bool player, bool on, bool hhOn)
        {
            return player ? hhOn : on;
        }

        // EA writes Motive.Decay only in the decay branch of UpdateMotiveWithDecay (the branch that computes the werewolf
        // multiplier); the hook seeds NaN, so a NaN after the call means the branch did not run.
        public static bool DecayRan(float decayAfter)
        {
            return !float.IsNaN(decayAfter);
        }

        // EA's decay result with the werewolf multiplier on the decay step, as EA's Energy line has it
        // (`num7 * num8`). Bladder: the whole step is scaled (VariableDecayByMoodlet: `num12 * num6 * num7`).
        // Fun: the multiplier rides with traitMultiplier, which UpdateFun uses only while Fun is above zero.
        // Outside 0..1 (tuning range 0.01-1.0) or 1: EA's result unchanged.
        public static float Scale(float before, float after, float mult, bool fun)
        {
            if (!(mult > 0f) || mult >= 1f) return after;
            if (fun && !(before > 0f)) return after;
            return before + (after - before) * mult;
        }

        // EA's result, kept as the mutant: the multiplier is computed and dropped.
        public static float EaResult(float before, float after, float mult, bool fun)
        {
            return after;
        }
    }
}
