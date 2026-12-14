using System;
using Ts3Fixes;

// Offline checks of GenFix1214Core (mods/ts3fixes/src/GenFix1214Core.cs, docs/2053). EA's own tests are the mutants.
static class GenFix1214Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    // EA's MakeDescendant body hair: mom (num < 40) then dad (!flag3 || num < 80); mom copies when momCopies
    static bool EaDadRuns(float num, bool momCopies) { bool flag3 = false; if (num < 40f) flag3 |= momCopies; return !flag3 || num < 80f; }
    // the fix: dad's call runs unless the call before it copied
    static bool FixDadRuns(float num, bool momCopies) { bool flag3 = false; if (num < 40f) flag3 |= momCopies; return !GenFix1214Core.SkipSecondBodyHair(flag3); }

    static int Main()
    {
        Check(EaDadRuns(10f, true), "mutant (EA): mom copied and dad still runs");
        Check(!FixDadRuns(10f, true), "fix: mom copied, dad skipped");
        Check(FixDadRuns(10f, false), "fix: mom copied nothing, dad runs (EA's fallback)");
        Check(FixDadRuns(60f, true) && FixDadRuns(95f, true), "fix: mom's branch not rolled, dad runs");
        Check(GenFix1214Core.SkipSecondBodyHair(true) && !GenFix1214Core.SkipSecondBodyHair(false), "skip rule");
        Check(GenFix1214Core.SwapPlantLists(0) && GenFix1214Core.SwapPlantLists(1) && !GenFix1214Core.SwapPlantLists(2), "plant swap: Bad and Good only, never Perfect");
        // EA: Good -> Evil list, Bad -> Normal list; after the swap Good reads Normal, Bad reads Evil
        string[] lists = { "Evil", "Normal" };  // [0] = kEvilTraits, [1] = kNormalTraits
        string good = lists[0], bad = lists[1];
        string t = lists[0]; lists[0] = lists[1]; lists[1] = t;
        string goodFix = lists[0], badFix = lists[1];
        Check(good == "Evil" && bad == "Normal", "mutant (EA): Good reads Evil, Bad reads Normal");
        Check(goodFix == "Normal" && badFix == "Evil", "fix: Good reads Normal, Bad reads Evil");
        Check(!GenFix1214Core.MutationPossible(0f) && !GenFix1214Core.MutationPossible(-0.1f) && GenFix1214Core.MutationPossible(0.15f), "occult: only a positive chance rolls");
        Console.WriteLine("genfix1214: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
