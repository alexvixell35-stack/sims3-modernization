namespace Ts3Fixes
{
    // Game-independent rule of firewalkskill (FirewalkSkill.cs, docs/2118). Self-check: tools/selftest/firewalkskill.
    public static class FirewalkSkillCore
    {
        // EA's MathHelpers.LinearInterpolate(minRange, maxRange, minValue, maxValue, input), restated.
        public static float Lerp(float minRange, float maxRange, float minValue, float maxValue, float input)
        {
            if (input < minRange) return minValue;
            if (input > maxRange || minRange == maxRange) return maxValue;
            return minValue + (input - minRange) / (maxRange - minRange) * (maxValue - minValue);
        }

        // What EA's GetSkillWeights computes: the two weight rows sit in the range slots and the skill span in the value slots.
        public static float[] EaWeights(float[] atMin, float[] atMax, int maxLevel, int level)
        {
            if (atMin == null || atMax == null || atMin.Length < 4 || atMax.Length < 4) return null;
            float[] r = new float[4];
            for (int i = 0; i < 4; i++) r[i] = Lerp(atMin[i], atMax[i], 0f, maxLevel, level);
            return r;
        }

        // What the tuning comment says: the weight goes from the min-skill row (level 0) to the max-skill row (max level).
        public static float[] Weights(float[] atMin, float[] atMax, int maxLevel, int level)
        {
            if (atMin == null || atMax == null || atMin.Length < 4 || atMax.Length < 4) return null;
            float[] r = new float[4];
            for (int i = 0; i < 4; i++) r[i] = Lerp(0f, maxLevel, atMin[i], atMax[i], level);
            return r;
        }

        public static bool Same(float[] a, float[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
