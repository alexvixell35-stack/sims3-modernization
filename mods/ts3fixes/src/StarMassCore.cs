namespace Ts3Fixes
{
    // Game-independent rules of StarMass.cs (docs/2122). Self-check: tools/selftest/starmass.
    public static class StarMassCore
    {
        // EA's Telescope.GetWeightedChance: weight / max(|difficulty - skill level|, 1).
        public static float Chance(int skillLevel, float weight, float difficulty)
        {
            float d = System.Math.Abs(difficulty - (float)skillLevel);
            if (d < 1f) d = 1f;
            return weight / d;
        }

        // The mass chances EA builds in CreateStar (array3) and then does not use: one per mass weight, null when the tuning
        // arrays are missing or differ in length.
        public static float[] MassChances(int skillLevel, float[] weights, float[] difficulties)
        {
            if (weights == null || difficulties == null || weights.Length == 0 || weights.Length != difficulties.Length) return null;
            float[] c = new float[weights.Length];
            for (int i = 0; i < c.Length; i++) c[i] = Chance(skillLevel, weights[i], difficulties[i]);
            return c;
        }

        // Is there a usable draw (some chance above 0)? Else EA's mass stays.
        public static bool Usable(float[] chances)
        {
            if (chances == null) return false;
            for (int i = 0; i < chances.Length; i++) if (chances[i] > 0f) return true;
            return false;
        }
    }
}
