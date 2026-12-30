// mutant: ["household Sim changed without the hh switch","return on && (hhOn || !player)","return on"]
// mutant: ["hh switch alone acts","return on && (hhOn","return (on || hhOn) && (hhOn"]
// mutant: ["chance 1.0 not scaled","v > 0f && v <= 1f","v > 0f && v < 1f"]
// mutant: ["negative chance scaled","v > 0f && v <= 1f","v > -1f && v <= 1f"]
// mutant: ["percent 1 made a fraction","v > 1f && v <= 100f","v >= 1f && v <= 100f"]
// mutant: ["percent above 100 made a fraction","v > 1f && v <= 100f","v > 1f"]
// mutant: ["gem weights of another length usable"," || weights.Length != guids",""]
// mutant: ["negative gem weight usable","if (!(weights[i] >= 0f)) return false;","if (!(weights[i] >= -1f)) return false;"]
// mutant: ["all-zero gem weights usable","sum > 0f && !float.IsInfinity(sum)","sum >= 0f && !float.IsInfinity(sum)"]
// mutant: ["infinite gem weight sum usable"," && !float.IsInfinity(sum)",""]
namespace Ts3Fixes
{
    // Game-independent rules of the chance-scale fixes (MathScan.cs, docs/2028). Self-check: tools/selftest/mathscan.
    public static class MathScanCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // A 0-1 chance that EA hands to a 0-100 roll (RandomUtil.RandomChance, InterpolatedChance), as a percent. Above 1
        // it is a percent already (a tuning mod may have fixed the value); 0, negatives and NaN stay.
        public static float Percent(float v) { return v > 0f && v <= 1f ? v * 100f : v; }

        // A 0-100 chance that EA hands to a 0-1 roll (RandomUtil.RandomChance01), as a fraction. 1 or less is a fraction
        // already; above 100 stays (the roll is always true either way).
        public static float Fraction(float v) { return v > 1f && v <= 100f ? v / 100f : v; }

        // ---- ufogemweights ----
        // The gem weights can pick from the gem list: the same length, not empty, no negative or NaN weight, a positive
        // finite sum (EA's GetWeightedIndex returns 0 for an all-zero list).
        public static bool GemPickUsable(int guids, float[] weights)
        {
            if (weights == null || guids <= 0 || weights.Length != guids) return false;
            float sum = 0f;
            for (int i = 0; i < weights.Length; i++)
            {
                if (!(weights[i] >= 0f)) return false;
                sum += weights[i];
            }
            return sum > 0f && !float.IsInfinity(sum);
        }
    }
}
