using System;
using Ts3Fixes;

// Offline checks of HouseboatSailorCore (mods/ts3fixes/src/HouseboatSailorCore.cs, docs/2193). Shipped tuning:
// kSailorChanceOfForcedTraitOnHouseboat 0.3 (code default 0.2). EA's hit chance is chance / 100 (RandomChance, 0-100 roll).
static class HouseboatSailorTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    static bool Near(float a, float b) { return Math.Abs(a - b) < 1e-5f; }

    // total chance of a forced Sailor: EA's roll, then the extra roll when EA missed
    static float Total(float c)
    {
        float ea = c > 0f ? Math.Min(1f, c / 100f) : 0f;
        return ea + (1f - ea) * HouseboatSailorCore.ExtraChance(c);
    }

    static int Main()
    {
        Check(Near(Total(0.3f), 0.3f), "shipped 0.3 gives 30 % in all");
        Check(Near(Total(0.2f), 0.2f), "code default 0.2 gives 20 %");
        Check(Near(Total(1f), 1f), "1 gives always");
        Check(HouseboatSailorCore.ExtraChance(0.3f) < 0.3f, "the extra roll is smaller than the tuned chance (EA's hit counts)");
        Check(HouseboatSailorCore.ExtraChance(0f) == 0f, "0: EA's result");
        Check(HouseboatSailorCore.ExtraChance(-0.5f) == 0f, "negative: EA's result");
        Check(HouseboatSailorCore.ExtraChance(30f) == 0f, "tuned as a percent (above 1): EA's roll already reads it, no extra roll");
        Check(HouseboatSailorCore.ExtraChance(float.NaN) == 0f, "NaN: EA's result");
        Check(HouseboatSailorCore.ExtraChance(float.PositiveInfinity) == 0f, "infinity: EA's result");
        for (int i = 1; i <= 100; i++)
        {
            float c = i / 100f, q = HouseboatSailorCore.ExtraChance(c);
            Check(q >= 0f && q <= 1f, "extra chance in [0, 1] at " + c);
            Check(Near(Total(c), c), "total equals tuning at " + c);
        }
        Check(HouseboatSailorCore.Want(false, true, false), "NPC mother under the base switch");
        Check(!HouseboatSailorCore.Want(true, true, false), "household mother needs the hh switch");
        Check(HouseboatSailorCore.Want(true, false, true), "household mother under the hh switch");
        Check(!HouseboatSailorCore.Want(false, false, true), "NPC mother not under the hh switch alone");
        Console.WriteLine(sFail == 0 ? "houseboatsailor selftest OK (" + sRun + " checks)" : sFail + " of " + sRun + " checks failed");
        return sFail == 0 ? 0 : 1;
    }
}
