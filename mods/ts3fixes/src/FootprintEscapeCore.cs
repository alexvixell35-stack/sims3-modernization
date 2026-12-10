namespace Ts3Fixes
{
    // Game-independent rules of footprintescape / footprintescapehh (FootprintEscape.cs, docs/660 §7). Checked offline by
    // tools/selftest/footprintescape.
    public static class FootprintEscapeCore
    {
        public const int kNone = 0, kWould = 1, kExempt = 2, kGo = 3;

        // Scope: footprintescape = Sims the player does not control; footprintescapehh adds household and selected Sims and
        // works only with footprintescape on. Base off: every case counts as "would".
        public static int Scope(bool kind, bool player, bool on, bool hhOn)
        {
            if (!kind) return kNone;
            if (!on) return kWould;
            if (player) return hhOn ? kGo : kExempt;
            return kGo;
        }

        // The case: a no-path plan whose blocker is a live object's footprint that holds the Sim's own spot.
        public static bool Kind(bool noPath, bool objectBlocker, bool ownerLive, bool inside)
        {
            return noPath && objectBlocker && ownerLive && inside;
        }

        // The one object the route may ignore: never a Sim, a portal (doors, stairs, ladders), a crib, an object out of the
        // world, or the target of the route or of the Sim's running interaction (the player's target never changes).
        public static bool Ignorable(bool isSim, bool portal, bool crib, bool inWorld, bool isTarget)
        {
            return !isSim && !portal && !crib && inWorld && !isTarget;
        }

        // The plan with the object ignored is walked only when it exists and ends on no Sim and in no crib.
        public static bool Walk(bool planned, bool endOnSim, bool endInCrib)
        {
            return planned && !endOnSim && !endInCrib;
        }

        // One try per Sim and object in kCoolMs of real time (no grace on every replan of the same stuck spot).
        public const int kCoolMs = 30000;

        public static bool Cooling(bool tried, int now, int last)
        {
            return tried && unchecked(now - last) >= 0 && unchecked(now - last) < kCoolMs;
        }
    }
}
