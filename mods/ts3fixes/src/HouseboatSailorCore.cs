namespace Ts3Fixes
{
    // Game-independent rule of HouseboatSailor.cs (docs/2193). Self-check: tools/selftest/houseboatsailor.
    public static class HouseboatSailorCore
    {
        // Who gets the fix: a pregnancy whose mother is a household (or unknown-scope) Sim under the hh switch, all others
        // under the base switch.
        public static bool Want(bool player, bool on, bool hhOn)
        {
            return player ? hhOn : on;
        }

        // EA rolls RandomChance(chance), a 0-100 percent roll, on kSailorChanceOfForcedTraitOnHouseboat, a 0-1 probability
        // ("Range: 0-1.0"; shipped 0.3), so it hits with chance/100. The chance of the extra 0-1 roll, made only after EA's
        // roll missed, that brings the total to chance: (chance - ea) / (1 - ea). 0 (EA's result) when the value is not a
        // finite number in (0, 1]: a value above 1 was tuned as a percent, and EA's roll already reads it that way.
        public static float ExtraChance(float chance)
        {
            if (!(chance > 0f && chance <= 1f)) return 0f;  // also NaN
            float ea = chance / 100f;
            float q = (chance - ea) / (1f - ea);
            if (q <= 0f) return 0f;
            return q > 1f ? 1f : q;
        }
    }
}
