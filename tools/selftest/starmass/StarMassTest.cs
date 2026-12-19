using System;
using Ts3Fixes;

// Offline checks of StarMassCore (mods/ts3fixes/src/StarMassCore.cs, docs/2122). EA's mass roll (the colour chances) as the mutant.
static class StarMassTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        float[] colourW = { 1f, 2f, 3f, 4f, 5f }, colourD = { 1f, 2f, 3f, 4f, 5f };
        float[] massW = { 1f, 2f, 3f, 4f, 5f, 6f }, massD = { 1f, 2f, 3f, 4f, 5f, 6f };
        // EA's chance formula
        Check(StarMassCore.Chance(0, 6f, 6f) == 1f, "skill 0, weight 6, difficulty 6: 6 / 6");
        Check(StarMassCore.Chance(6, 6f, 6f) == 6f, "skill on the difficulty: divisor floored at 1");
        Check(StarMassCore.Chance(10, 2f, 2f) == 0.25f, "skill 10, difficulty 2: 2 / 8");
        // the fixed draw covers every mass, the mutant (colour chances) one fewer
        float[] mass = StarMassCore.MassChances(10, massW, massD);
        float[] mutant = StarMassCore.MassChances(10, colourW, colourD);
        Check(mass != null && mass.Length == 6, "six mass chances (Tiny .. Ginormus)");
        Check(mutant != null && mutant.Length == 5, "mutant: EA's colour chances have five, so mass 5 (Ginormus) can never come up");
        Check(mass[5] > 0f, "Ginormus has a chance with the mass tuning");
        Check(mass[5] > mass[0], "at Logic 10 the heaviest mass is likelier than the lightest (tuning order)");
        // guards
        Check(StarMassCore.MassChances(0, null, massD) == null, "missing weights: EA's mass stays");
        Check(StarMassCore.MassChances(0, massW, colourD) == null, "length mismatch: EA's mass stays");
        Check(!StarMassCore.Usable(new float[] { 0f, 0f }), "all chances 0: EA's mass stays");
        Check(StarMassCore.Usable(mass), "tuned chances are usable");
        Console.WriteLine("starmass: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
