using System;
using Ts3Fixes;

// Offline checks of OmniSeedQualityCore (mods/ts3fixes/src/OmniSeedQualityCore.cs, docs/2199). EA's pick as the mutant.
static class OmniSeedQualityTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    // the enum values of Sims3.Gameplay.Objects.Quality: Any = -1, Horrifying = 1 .. Perfect = 11
    enum Q { Any = -1, Horrifying = 1, Putrid, Foul, Bad, Neutral, Nice, VeryNice, Great, Excellent, Outstanding, Perfect }

    static int Main()
    {
        Array e = Enum.GetValues(typeof(Q));
        int[] values = new int[e.Length];
        for (int i = 0; i < e.Length; i++) values[i] = (int)(Q)e.GetValue(i);
        Check(values.Length == 12, "the enum has 12 values, Any among them");
        // EA: RandomUtil.GetInt(values.Length - 1) is minValue + (int)((max - min + 1) * NextDouble()): rolls 0..11, all 12 indexes
        int anyHits = 0;
        for (int roll = 0; roll <= values.Length - 1; roll++) if (OmniSeedQualityCore.EaPick(values, roll) == OmniSeedQualityCore.kAny) anyHits++;
        Check(anyHits == 1, "mutant: one of EA's 12 rolls is Any");
        // the fix
        Check(OmniSeedQualityCore.Fixed(OmniSeedQualityCore.kAny, 1) == 1, "Any, roll 1: Horrifying");
        Check(OmniSeedQualityCore.Fixed(OmniSeedQualityCore.kAny, 11) == 11, "Any, roll 11: Perfect");
        Check(OmniSeedQualityCore.Fixed(OmniSeedQualityCore.kAny, 0) == OmniSeedQualityCore.kAny, "roll out of range: EA's value");
        Check(OmniSeedQualityCore.Fixed(OmniSeedQualityCore.kAny, 12) == OmniSeedQualityCore.kAny, "roll 12: EA's value");
        for (int q = 1; q <= 11; q++) Check(OmniSeedQualityCore.Fixed(q, 3) == q, "real quality " + q + " stays");
        bool allReal = true;
        for (int roll = 0; roll < values.Length; roll++)
        {
            int q = OmniSeedQualityCore.Fixed(OmniSeedQualityCore.EaPick(values, roll), 1 + roll % 11);
            if (q < 1 || q > 11) allReal = false;
        }
        Check(allReal, "after the fix every pick is a real quality 1-11");
        Check(OmniSeedQualityCore.EaPick(values, 12) == OmniSeedQualityCore.kAny && OmniSeedQualityCore.EaPick(null, 0) == OmniSeedQualityCore.kAny, "EaPick guards");
        Console.WriteLine("omniseedquality: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
