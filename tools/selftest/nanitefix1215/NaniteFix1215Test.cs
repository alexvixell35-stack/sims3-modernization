using System;
using Ts3Fixes;

// Offline checks of NaniteFix1215Core (mods/ts3fixes/src/NaniteFix1215Core.cs, docs/2071). EA's own outcome as the mutant.
static class NaniteFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // mutant (EA): a hit on the "better" roll downgrades Rare and ExtraordinarilyUnusual to LiteNanite
        Check(NaniteFix1215Core.EaOutcome(NaniteFix1215Core.Rare, true) == NaniteFix1215Core.LiteNanite, "EA: Rare + hit = LiteNanite");
        Check(NaniteFix1215Core.EaOutcome(NaniteFix1215Core.ExtraordinarilyUnusual, true) == NaniteFix1215Core.LiteNanite, "EA: ExtraordinarilyUnusual + hit = LiteNanite");
        Check(NaniteFix1215Core.EaOutcome(NaniteFix1215Core.Common, true) == NaniteFix1215Core.Upgraded && NaniteFix1215Core.EaOutcome(NaniteFix1215Core.Uncommon, true) == NaniteFix1215Core.Upgraded, "EA: Common / Uncommon + hit upgrade");
        for (int r = 0; r < 4; r++) Check(NaniteFix1215Core.EaOutcome(r, false) == NaniteFix1215Core.SameRarity, "EA: a miss is the same rarity (" + r + ")");
        // fix
        Check(NaniteFix1215Core.FixedOutcome(NaniteFix1215Core.Rare, true) == NaniteFix1215Core.SameRarity, "fixed: Rare + hit = same rarity");
        Check(NaniteFix1215Core.FixedOutcome(NaniteFix1215Core.ExtraordinarilyUnusual, true) == NaniteFix1215Core.SameRarity, "fixed: ExtraordinarilyUnusual + hit = same rarity");
        Check(NaniteFix1215Core.FixedOutcome(NaniteFix1215Core.Common, true) == NaniteFix1215Core.Upgraded && NaniteFix1215Core.FixedOutcome(NaniteFix1215Core.Uncommon, true) == NaniteFix1215Core.Upgraded, "fixed: Common / Uncommon keep EA's upgrade");
        for (int r = 0; r < 4; r++) Check(NaniteFix1215Core.FixedOutcome(r, false) == NaniteFix1215Core.EaOutcome(r, false), "fixed: a miss is unchanged (" + r + ")");
        Check(!NaniteFix1215Core.ZeroChance(0) && !NaniteFix1215Core.ZeroChance(1) && NaniteFix1215Core.ZeroChance(2) && NaniteFix1215Core.ZeroChance(3), "chance zeroed only above Uncommon");
        Console.WriteLine("nanitefix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
