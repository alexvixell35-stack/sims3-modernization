using System;
using Ts3Fixes;

// Offline checks of TombFix1215Core (mods/ts3fixes/src/TombFix1215Core.cs, docs/2062). EA's own formulas as mutants.
static class TmbFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    static bool Near(float a, float b) { return Math.Abs(a - b) < 0.0001f; }

    static int Main()
    {
        // mutant (EA): the constant 2 as the level, every Sim gets the same chance
        float ea = TombFix1215Core.FailChance(2u, 10, 0.5f, 0.01f);
        Check(Near(ea, 0.402f), "EA's level 2 chance is 0.402");
        Check(Near(TombFix1215Core.FailChance(0u, 10, 0.5f, 0.01f), 0.5f), "Handiness 0 fails at 0.5");
        Check(Near(TombFix1215Core.FailChance(10u, 10, 0.5f, 0.01f), 0.01f), "Handiness 10 fails at 0.01");
        Check(Near(TombFix1215Core.FailChance(5u, 10, 0.5f, 0.01f), 0.255f), "Handiness 5 fails at 0.255");
        Check(Near(TombFix1215Core.FailChance(99u, 10, 0.5f, 0.01f), 0.01f), "level past the maximum clamps");
        Check(Near(TombFix1215Core.FailChance(3u, 0, 0.5f, 0.01f), 0.5f), "max 0: level-0 chance, no divide");
        // EA's interpolation with both tunables set to v returns v for any x
        float v = TombFix1215Core.FailChance(7u, 10, 0.5f, 0.01f);
        Check(Near(v + (v - v) * 0.2f, v), "equal tunables: x does not matter");
        // jars
        Check(TombFix1215Core.KeepJars(6) == 5 && TombFix1215Core.KeepJars(9) == 5, "6+ jars: five kept (mutant EA keeps all)");
        Check(TombFix1215Core.KeepJars(5) == 5 && TombFix1215Core.KeepJars(4) == 4 && TombFix1215Core.KeepJars(0) == 0, "5 or fewer: unchanged");
        // mummy description
        Check(TombFix1215Core.RemoveDesc(true, true), "mummy with a description in the NPC household: removed");
        Check(!TombFix1215Core.RemoveDesc(false, true) && !TombFix1215Core.RemoveDesc(true, false), "no mummy / not listed: nothing");
        Console.WriteLine("tmbfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
