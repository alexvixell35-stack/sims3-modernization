namespace Ts3Fixes
{
    // Game-independent rule of spellchance (SpellChance.cs, docs/2229). Self-check: tools/selftest/spellchance.
    public static class SpellChanceCore
    {
        // Who gets the fix: a caster of the active household (or of unknown scope) under the hh switch, all others under the base switch.
        public static bool Want(bool household, bool on, bool hhOn)
        {
            return household ? hhOn : on;
        }

        // MagicWand.SuccessChance adds kMoonPhaseSuccessRateModifier[phase] to a chance that every other term keeps in
        // percent (base 80 or 100, 3 per skill level, 4 per spell level, 10 when low on magic; RandomUtil.RandomChance
        // takes 0-100). EA ships the moon row on a 0-1 scale (0.25 at full moon; code default 0.2 full / -0.2 new moon),
        // so the moon moves the chance by a quarter of a point. The factor that puts the row on the chance's scale: 100
        // when every entry is within -1..1 and one is not 0 (EA's shipped scale); 1 (EA's sum unchanged) for any other
        // row, such as a mod that already retuned it to percents, an empty row or one with NaN.
        public static float MoonScale(float[] row)
        {
            if (row == null || row.Length == 0) return 1f;
            bool any = false;
            foreach (float v in row)
            {
                if (!(v >= -1f && v <= 1f)) return 1f;  // percents, or NaN
                if (v != 0f) any = true;
            }
            return any ? 100f : 1f;
        }

        // What the hook adds to EA's result. moon: the row entry for tonight's phase; scale: MoonScale of the row.
        // upgrade: the roll is MagicallyUpgrade's, which asks for SpellType.IceBlast's level instead of Upgrade's, so EA
        // subtracts iceLevel * perLevel where its own tuning says upgradeLevel * perLevel.
        public static float Delta(float moon, float scale, bool upgrade, int iceLevel, int upgradeLevel, float perLevel)
        {
            float d = moon * (scale - 1f);
            if (upgrade) d += (iceLevel - upgradeLevel) * perLevel;
            return d;
        }
    }
}
