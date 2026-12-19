namespace Ts3Fixes
{
    // Game-independent rules of OmniSeedQuality.cs (docs/2199). Self-check: tools/selftest/omniseedquality.
    public static class OmniSeedQualityCore
    {
        public const int kAny = -1;        // Quality.Any
        public const int kLowest = 1;      // Quality.Horrifying
        public const int kHighest = 11;    // Quality.Perfect

        // EA's "RandomQuality" omni seed pick: Enum.GetValues(typeof(Quality)) has 12 entries (Any and Horrifying..Perfect) and
        // RandomUtil.GetInt(Length - 1) includes the top index, so every one of the 12 is picked, Any too (1 in 12).
        public static int EaPick(int[] values, int roll)
        {
            if (values == null || roll < 0 || roll >= values.Length) return kAny;
            return values[roll];
        }

        // The quality a seed is made with: a real quality stays; Any (which only EA's random pick passes here) becomes the roll
        // of EA's own RandomQuality rule for plantables, GetInt(1, 11). A roll outside 1-11 keeps EA's value.
        public static int Fixed(int quality, int roll)
        {
            if (quality != kAny) return quality;
            if (roll < kLowest || roll > kHighest) return quality;
            return roll;
        }
    }
}
