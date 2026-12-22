namespace Ts3Fixes
{
    // gypsyfishpick, relicregalarm, crowdendalarm, bowlcosmicalarm (Sib3Fix1205.cs, docs/926): the game-independent rules,
    // checked offline by tools/selftest/sib3fix1205.
    public static class Sib3Fix1205Core
    {
        // gypsyfishpick. EA picks table[RandomUtil.GetInt(0, table.Length)]: GetInt is inclusive, so the pick is one of
        // Length + 1 indexes and the last one throws. The fix hands EA a table one longer whose extra last entry is a
        // uniform pick from the real table (preRoll in 0..Length-1, drawn first): every fish then comes up with chance
        // 1/(L+1) + 1/(L+1) * 1/L = 1/L, EA's intended uniform pick, and no index is out of range.
        public static T[] Extend<T>(T[] table, int preRoll)
        {
            if (table == null || table.Length == 0 || preRoll < 0 || preRoll >= table.Length) return null;
            T[] r = new T[table.Length + 1];
            for (int i = 0; i < table.Length; i++) r[i] = table[i];
            r[table.Length] = table[preRoll];
            return r;
        }

        // The three alarm fixes: should the hook remove the held handle through the right alarm manager?
        // EA removes it through the wrong one (a no-op), so this only ever removes an alarm EA meant to remove.
        public static bool RemoveRight(bool on, bool handleValid) { return on && handleValid; }
    }
}
