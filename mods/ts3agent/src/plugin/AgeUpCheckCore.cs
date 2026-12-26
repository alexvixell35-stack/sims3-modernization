namespace Ts3Agent
{
    // Game-independent part of Handlers/AgeUpLeftoverCheck.cs. Self-check: tools/selftest/ageupabort.
    public static class AgeUpCheckCore
    {
        // Verdict of "keep ages": one age (AgeGenderSpecies & AgeMask) per outfit, 0 = could not be read. A known other age
        // is WRONG even beside unreadable ones; no outfit at all is unreadable, not ok.
        public const string kOutfitOk = "ok", kOutfitWrong = "WRONG", kOutfitUnread = "UNREADABLE";
        public static string OutfitVerdict(int simAge, int[] outfitAges)
        {
            bool unread = outfitAges.Length == 0;
            foreach (int a in outfitAges)
            {
                if (a == 0) unread = true;
                else if (a != simAge) return kOutfitWrong;
            }
            return unread ? kOutfitUnread : kOutfitOk;
        }
    }
}
