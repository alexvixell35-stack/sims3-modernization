using System;
using Ts3Fixes;

// Offline checks of SpawnPopCore (mods/ts3fixes/src/SpawnPop.cs, docs/2043). The mutant rows are EA's own formulas:
// each one must give the broken number the fix is there to change.
static class SpawnPopTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's NPCAnimal.ScoreLot for a commercial lot: base 1 (0 when shooed), weighted only when the index is > 0
    static float EaScore(float num, int index, float[] w, float commercial)
    {
        if (index > 0) num *= w[index];
        return num * commercial;
    }

    // what the tuning comment says: every preferred type weighted
    static float Meant(float num, int index, float[] w, float commercial)
    {
        if (index >= 0) num *= w[index];
        return num * commercial;
    }

    static int Main()
    {
        // 1. npcanimalbigpark, shipped tuning: deer kBigPark/kSmallPark/kFishingSpot 14/30/20, commercial x2;
        //    raccoon 3/1/1, commercial x1
        float[] deer = { 14f, 30f, 20f }, raccoon = { 3f, 1f, 1f };
        Check(EaScore(1f, 0, deer, 2f) == 2f, "mutant (EA): a deer scores a big park 2");
        Check(SpawnPopCore.BigParkScore(false, 0, deer, EaScore(1f, 0, deer, 2f)) == 28f, "deer: big park 28 (14 x 2)");
        Check(EaScore(1f, 0, raccoon, 1f) == 1f && SpawnPopCore.BigParkScore(false, 0, raccoon, 1f) == 3f, "raccoon: big park 1 -> 3");
        bool same = true;
        float[][] tunings = { deer, raccoon };
        foreach (float[] w in tunings)
            for (int i = -1; i < w.Length; i++)
                for (int n = 0; n < 2; n++)
                    if (SpawnPopCore.BigParkScore(false, i, w, EaScore(n, i, w, 2f)) != Meant(n, i, w, 2f)) same = false;
        Check(same, "every index and base: EA's score fixed equals the tuned formula");
        Check(SpawnPopCore.BigParkScore(false, 1, deer, 60f) == 60f && SpawnPopCore.BigParkScore(false, -1, deer, 2f) == 2f, "other preferred type or not preferred: EA's score");
        Check(SpawnPopCore.BigParkScore(true, 0, deer, 1f) == 1f, "residential lot: EA's score");
        Check(SpawnPopCore.BigParkScore(false, 0, deer, 0f) == 0f, "shooed or gnome (0): stays 0");
        Check(SpawnPopCore.BigParkScore(false, 0, null, 2f) == 2f && SpawnPopCore.BigParkScore(false, 0, new float[0], 2f) == 2f, "no weights: EA's score");

        // 2. occultpopdenom
        bool exact = true;
        for (int n = 0; n <= 300 && exact; n++)
            for (int ea = Math.Max(n, 1); ea <= 3000 && exact; ea += 7)
            {
                float share = (float)n / (float)ea;  // EA's Value
                int fix = Math.Max(n, ea * 3 / 4);
                if (SpawnPopCore.Numerator(share, ea) != n) exact = false;
                if (fix > 0 && (float)SpawnPopCore.OccultShare(share, ea, fix) != (float)((float)n / (float)fix)) exact = false;
            }
        Check(exact, "n read back from EA's share exactly; fixed share = n / fixed humans (n <= 300, up to 3000 humans)");
        float eaShare = 12f / 312f;
        Check(eaShare < 0.05f, "mutant (EA): 12 vampires of 240 counted humans, 312 in every household: 3.8%, under the 5% tuning point");
        Check((float)SpawnPopCore.OccultShare(eaShare, 312, 240) == (float)(12f / 240f), "fixed: 12 / 240 = 5%");
        Check(SpawnPopCore.OccultShare(0f, 0, 0) == 0f && SpawnPopCore.Numerator(0f, 0) == 0, "no human anywhere: EA's 0");
        Check(SpawnPopCore.OccultShare(0f, 40, 0) == 0f, "humans only in special households: 0, as EA does for none");
        Check((float)SpawnPopCore.OccultShare(eaShare, 312, 312) == (float)eaShare, "same count both ways: EA's share");
        Check(float.IsNaN(SpawnPopCore.OccultShare(float.NaN, 10, 5)), "a share that cannot be read back: EA's");

        // 3. mausoleumghostguard
        Check(SpawnPopCore.RedirectBusy(true, false, true, true), "field trip pick, ghost out, same lot: a free urn instead");
        Check(!SpawnPopCore.RedirectBusy(false, false, true, true), "not inside the field trip update: EA's spawn");
        Check(!SpawnPopCore.RedirectBusy(true, true, true, true), "burial ground spawn: EA's");
        Check(!SpawnPopCore.RedirectBusy(true, false, false, true), "ghost in its urn: EA's pick stands");
        Check(!SpawnPopCore.RedirectBusy(true, false, true, false), "an urn on another lot: EA's");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
