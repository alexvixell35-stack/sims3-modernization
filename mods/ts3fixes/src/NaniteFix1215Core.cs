namespace Ts3Fixes
{
    // Game-independent rules of NaniteFix1215.cs (docs/2071). Self-check: tools/selftest/nanitefix1215.
    public static class NaniteFix1215Core
    {
        public const int Common = 0, Uncommon = 1, Rare = 2, ExtraordinarilyUnusual = 3;
        public const int SameRarity = 0, LiteNanite = 1, Upgraded = 2;

        // EA's CleanWithNanites.Run outcome: the "better" roll hits (betterRoll): Common and Uncommon upgrade, every other rarity
        // keeps LiteNanite; the roll misses: the same-rarity pick.
        public static int EaOutcome(int rarity, bool betterRoll)
        {
            if (!betterRoll) return SameRarity;
            return rarity == Common || rarity == Uncommon ? Upgraded : LiteNanite;
        }

        // nanitetrashrare: kChanceOfBetterNanite is set to 0 for the roll when the terrarium is above Uncommon, so EA's own miss branch
        // (the same-rarity pick) runs for it.
        public static bool ZeroChance(int rarity)
        {
            return rarity > Uncommon;
        }

        // the outcome with the fix: a zeroed chance never hits
        public static int FixedOutcome(int rarity, bool betterRoll)
        {
            return EaOutcome(rarity, betterRoll && !ZeroChance(rarity));
        }
    }
}
