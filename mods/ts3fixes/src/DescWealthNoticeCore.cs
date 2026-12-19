namespace Ts3Fixes
{
    // Game-independent rules of DescWealthNotice.cs (docs/2140). Self-check: tools/selftest/descwealthnotice.
    public static class DescWealthNoticeCore
    {
        // The household worth FutureDescendantHouseholdInfo.CalculateHouseholdScores scores: family funds, or the total
        // worth when EA's kUseActiveHouseholdHomeLotValue is set, plus the value of all owned properties.
        public static int Worth(bool useHomeLotValue, int familyFunds, int totalWorth, int properties)
        {
            return (useHomeLotValue ? totalWorth : familyFunds) + properties;
        }

        // EA's notice test: the wealth band moved since the last notice.
        public static bool BandMoved(int previousBand, int newBand) { return previousBand != newBand; }
    }
}
