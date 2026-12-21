namespace Ts3Fixes
{
    // Game-independent rules of OccultMask.cs (docs/2366). OccultTypes is a flags enum; values are passed as uint.
    // Self-check: tools/selftest/occultmask.
    public static class OccultMaskCore
    {
        static bool TwoOrMore(uint types) { return types != 0 && (types & (types - 1)) != 0; }

        // Backpack: EA switches on the whole mask, so a Sim with two occult types falls to the "allowed" default even when
        // one of them may not wear a backpack. A single type (or none) is left to EA.
        public static bool PackBlocked(bool on, uint types, uint noPack) { return on && TwoOrMore(types) && (types & noPack) != 0; }

        // Temperature: EA's vampire floor applies only when the mask equals Vampire. Apply it to a mask with Vampire plus
        // another type when EA's own two caps did not apply (an occult outside the temperature set, unless the imaginary
        // friend is real) and no Cold-immune trait or Polar Bear Club buff sets the floor after it.
        public static bool VampireFloor(bool on, uint types, uint vampire, uint tempOccults, bool imaginaryReal, bool coldImmune, bool polarBear)
        {
            if (!on || (types & vampire) == 0 || types == vampire) return false;
            bool bothCaps = (types | tempOccults) != tempOccults && !imaginaryReal;
            return !bothCaps && !coldImmune && !polarBear;
        }
    }
}
