namespace Ts3Fixes
{
    // Game-independent rules of TombFix1215.cs (docs/2062). Self-check: tools/selftest/tmbfix1215.
    public static class TombFix1215Core
    {
        // disarmskill: EA's MathHelpers.LinearInterpolate(0, max, chance0, chance10, x) with x = the Sim's Handiness level.
        // EA passes the constant 2 for x (the level it reads is dropped), so every Sim gets chance0 + 0.2 * (chance10 - chance0).
        public static float FailChance(uint level, int max, float chance0, float chance10)
        {
            if (max <= 0) return chance0;
            float t = (float)level / (float)max;
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;
            return chance0 + (chance10 - chance0) * t;
        }

        // canopicjars: EA's GetMummyIngredients keeps adding jars past the 5 it put in use, the summon needs exactly 5.
        // Returns how many entries the list keeps.
        public static int KeepJars(int count)
        {
            return count > 5 ? 5 : count;
        }

        // mummyleak: remove the destroyed mummy's description from the NPC household?
        public static bool RemoveDesc(bool hasMummy, bool descInNpc)
        {
            return hasMummy && descInNpc;
        }
    }
}
