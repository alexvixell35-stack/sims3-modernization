namespace Ts3Fixes
{
    // Game-independent rule of cakecarrier (CakeCarrier.cs, docs/2091). Self-check: tools/selftest/cakecarrier.
    public static class CakeCarrierCore
    {
        // What "Have Birthday For" does for the chosen Sim. 0 = EA's code (not a baby or toddler, or EA's pick can carry),
        // 1 = push the carry to the best human carrier instead, 2 = would (switch off), 3 = EA's code, no human carrier on the lot.
        public const int kEa = 0, kHuman = 1, kWould = 2, kNoHuman = 3;
        // mutant: ["child birthdays taken over","!babyOrToddler) return kEa","false) return kEa"]
        // mutant: ["human picks taken over","eaPickCarries) return kEa","false) return kEa"]
        // mutant: ["no carrier pushed","!humanFound) return kNoHuman","false) return kNoHuman"]
        // mutant: ["off takes over","!on) return kWould","false) return kWould"]
        // babyOrToddler: the birthday Sim; eaPickCarries: EA's pick (highest liking, age teen or above, any species) is a human
        // who can carry the child (EA picks nobody only when no teen-or-above Sim is on the lot: then EA's code too);
        // humanFound: a human teen-or-above Sim on the lot (or the Sim who clicked) can carry.
        public static int Decide(bool on, bool babyOrToddler, bool eaPickCarries, bool humanFound)
        {
            if (!babyOrToddler) return kEa;
            if (eaPickCarries) return kEa;
            if (!humanFound) return kNoHuman;
            if (!on) return kWould;
            return kHuman;
        }

        // Carrier rule: EA's own test (teen or above) plus the species a carry needs.
        public static bool CanCarry(bool human, bool teenOrAbove) { return human && teenOrAbove; }
    }
}
