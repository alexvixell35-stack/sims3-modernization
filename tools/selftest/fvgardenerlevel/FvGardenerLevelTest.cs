using System;
using Ts3Fixes;

// Offline self-check of FvGardenerLevelCore (docs/2187).
static class FvGardenerLevelTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        float[] ea = { 10f, 15f, 20f, 25f, 30f, 35f, 40f, 45f, 50f, 55f };  // EA's default shape (10 entries)
        float[] p = FvGardenerLevelCore.Padded(ea);
        Check(p != null && p.Length == 11, "EA shape padded to 11");
        for (int level = 1; level <= 10; level++)
            Check(p != null && p[level] == ea[FvGardenerLevelCore.ClampedIndex(level)], "level " + level + " reads EA's clamped entry");
        Check(ea.Length == 10 && ea[9] == 55f, "EA's array is not changed");
        Check(FvGardenerLevelCore.Padded(p) == null, "already padded: left alone");
        Check(FvGardenerLevelCore.Padded(new float[9]) == null, "too short for EA's clamp: left to EA");
        Check(FvGardenerLevelCore.Padded(new float[12]) == null, "longer tuning: left to EA");
        Check(FvGardenerLevelCore.Padded(null) == null, "null: left to EA");
        Console.WriteLine(sFails == 0 ? "fvgardenerlevel selftest: ok" : "fvgardenerlevel selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
