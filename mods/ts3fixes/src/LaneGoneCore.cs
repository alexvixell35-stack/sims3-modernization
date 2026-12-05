using System;

namespace Ts3Fixes
{
    // Game-independent rules of LaneGone.cs (docs/989), checked offline by tools/selftest/lanegone.
    //
    // A portal (door, gate, stairs, ladder) keeps one row per Sim that holds one of its lanes. The row leaves when that
    // Sim's route actions finish. A Sim object that is destroyed while it holds a lane never finishes them: its row stays,
    // and the game's lane search refuses every Sim that comes from the other end until the portal is reset.
    public static class LaneGoneCore
    {
        public const int kKeep = 0, kFree = 1, kWould = 2, kExempt = 3;

        // A row is stale only when its holder's native object no longer exists (the test EA's own elevator unlock uses).
        // The asking Sim's own row and an unreadable holder are never stale.
        public static bool Stale(bool holderKnown, bool holderIsAsker, bool holderObjectValid)
        {
            return holderKnown && !holderIsAsker && !holderObjectValid;
        }

        public static int Decide(int staleRows, bool fixOn, bool inScope)
        {
            if (staleRows <= 0) return kKeep;   // every holder still exists: the game's refusal stands
            if (!fixOn) return kWould;
            if (!inScope) return kExempt;
            return kFree;                       // free the stale rows the way the game frees a lane, then ask the game again
        }
    }
}
