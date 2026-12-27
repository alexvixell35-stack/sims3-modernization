using System;
using Ts3Fixes;

// Offline checks of SpellChanceCore (mods/ts3fixes/src/SpellChanceCore.cs, docs/2229). Shipped tuning (MagicWand):
// kMoonPhaseSuccessRateModifier = 0.25, 0 x7; kSpellLevels Ice Blast 2, Upgrade 3; kSpellLevelSuccessRateMultiplier 4;
// code default row 0.2, 0, 0, 0, -0.2, 0, 0, 0.
static class SpellChanceTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        float[] shipped = { 0.25f, 0f, 0f, 0f, 0f, 0f, 0f, 0f };
        float[] code = { 0.2f, 0f, 0f, 0f, -0.2f, 0f, 0f, 0f };
        float k = SpellChanceCore.MoonScale(shipped);
        Check(k == 100f, "shipped 0-1 row scales by 100");
        Check(SpellChanceCore.MoonScale(code) == 100f, "code default row (with a negative new moon) scales by 100");
        Check(SpellChanceCore.MoonScale(new float[] { 25f, 0f, 0f, 0f, -20f, 0f, 0f, 0f }) == 1f, "a row already in percent stays");
        Check(SpellChanceCore.MoonScale(new float[] { 0.5f, 2f }) == 1f, "a mixed row stays (one entry over 1)");
        Check(SpellChanceCore.MoonScale(new float[8]) == 1f, "an all-zero row stays");
        Check(SpellChanceCore.MoonScale(null) == 1f && SpellChanceCore.MoonScale(new float[0]) == 1f, "missing row stays");
        Check(SpellChanceCore.MoonScale(new float[] { float.NaN, 0.1f }) == 1f, "NaN row stays");
        // full moon: EA adds 0.25; with the fix the chance gets 25 points in all
        float full = SpellChanceCore.Delta(0.25f, k, false, 2, 3, 4f);
        Check(Math.Abs(0.25f + full - 25f) < 1e-3, "full moon adds 25 points in all, got " + (0.25f + full));
        Check(SpellChanceCore.Delta(0f, k, false, 2, 3, 4f) == 0f, "other phases: EA's result");
        Check(Math.Abs(-0.2f + SpellChanceCore.Delta(-0.2f, 100f, false, 2, 3, 4f) + 20f) < 1e-3, "code-default new moon takes 20 points");
        Check(SpellChanceCore.Delta(25f, 1f, false, 2, 3, 4f) == 0f, "percent row: nothing added");
        // Upgrade rolled with Ice Blast's level 2 instead of its own 3: 4 points off
        Check(SpellChanceCore.Delta(0f, k, true, 2, 3, 4f) == -4f, "Upgrade: -4 points (level 3 vs 2, 4 per level)");
        Check(SpellChanceCore.Delta(0f, k, true, 3, 3, 4f) == 0f, "equal levels (code default 3 / 3): nothing");
        Check(Math.Abs(SpellChanceCore.Delta(0.25f, k, true, 2, 3, 4f) - (24.75f - 4f)) < 1e-3, "full moon and Upgrade add up");
        // scope
        Check(SpellChanceCore.Want(false, true, false), "NPC caster, base switch on");
        Check(!SpellChanceCore.Want(true, true, false), "household caster needs the hh switch");
        Check(SpellChanceCore.Want(true, false, true), "household caster, hh on");
        Check(!SpellChanceCore.Want(false, false, true), "NPC caster, only hh on");
        Console.WriteLine("spellchance selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
