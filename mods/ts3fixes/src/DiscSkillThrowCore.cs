namespace Ts3Fixes
{
    // Game-independent rule of discskillthrow (DiscSkillThrow.cs, docs/2746). Self-check: tools/selftest/discskillthrow.
    public static class DiscSkillThrowCore
    {
        // EA's floor for the thrower's Athletic level (an unlearned skill reads -1).
        public static int Level(int skillLevel) { return skillLevel < 1 ? 1 : skillLevel; }

        // EA's chance as shipped: level / maxLevel with two ints, so 0 below the top level and 1 at it.
        public static float EaChance(int level, int maxLevel)
        {
            if (maxLevel <= 0) return 1f;
            return Level(level) / maxLevel;
        }

        // The chance EA rolls with RandomChance01: the level's share of the top level.
        public static float Chance(int level, int maxLevel)
        {
            if (maxLevel <= 0) return 1f;
            float c = (float)Level(level) / maxLevel;
            return c > 1f ? 1f : c;
        }

        // Does the integer division change the roll for this thrower?
        public static bool Differs(int level, int maxLevel) { return EaChance(level, maxLevel) != Chance(level, maxLevel); }
    }
}
