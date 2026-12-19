using System;
using Ts3Fixes;

// Offline self-check of OutfitIdxSyncCore (docs/2110).
static class OutfitIdxSyncTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        const int L = OutfitIdxSyncCore.kLeave, S = OutfitIdxSyncCore.kSync, H = OutfitIdxSyncCore.kHhLeft;
        // the bug: worn last outfit of 2 deleted -> index 1, count 1 (EA's `1 > 1` misses it)
        Check(OutfitIdxSyncCore.Decide(true, false, false, false, 1, 1) == S, "NPC index == count: re-read");
        Check(OutfitIdxSyncCore.Decide(false, true, true, false, 1, 1) == S, "household index == count, hh on: re-read");
        Check(OutfitIdxSyncCore.Decide(true, false, true, false, 1, 1) == H, "household, hh off: left to EA (counted)");
        Check(OutfitIdxSyncCore.Decide(false, false, true, false, 1, 1) == L, "both off: EA");
        Check(OutfitIdxSyncCore.Decide(false, true, false, false, 1, 1) == L, "NPC with only hh on: EA");
        Check(OutfitIdxSyncCore.Decide(true, true, false, false, 3, 1) == S, "index > count (EA's own case, other callers): re-read");
        Check(OutfitIdxSyncCore.Decide(true, true, false, false, 0, 1) == L && OutfitIdxSyncCore.Decide(true, true, true, false, 2, 5) == L, "valid index: nothing");
        Check(OutfitIdxSyncCore.Decide(true, true, false, true, 1, 1) == L, "outfit swap pending: nothing");
        Check(OutfitIdxSyncCore.Decide(true, true, false, false, 0, 0) == S, "category with no outfits: re-read (EA's fallback keeps the info)");
        Check(OutfitIdxSyncCore.Install(true, false) && OutfitIdxSyncCore.Install(false, true) && !OutfitIdxSyncCore.Install(false, false), "install only when a switch is on");
        // mutant guard: the boundary must be >= (index < count leaves)
        for (int c = 0; c < 4; c++) for (int i = 0; i < 6; i++)
            Check((OutfitIdxSyncCore.Decide(true, true, false, false, i, c) == S) == (i >= c), "boundary i=" + i + " c=" + c);

        Console.WriteLine(sFails == 0 ? "outfitidxsync selftest: ok" : "outfitidxsync selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
