namespace Ts3Fixes
{
    // Game-independent rules of the reaction and behaviour fixes (Reactions.cs, docs/2029). Self-check: tools/selftest/reactions.
    public static class ReactionsCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. vampiredangeronenter ----
        // The danger reaction goes with Hunted being added (EA's enter callback), not with it being removed (EA's exit).
        public static bool VampReact(bool hadHunted, bool hasHunted) { return !hadHunted && hasHunted; }

        // ---- 2. shycountfilter ----
        // A Sim below friend status counts toward Feeling Shy as EA's Loner test (TooManyPeople) counts a Sim nearby:
        // child or older, human, in the Shy Sim's room.
        public static bool ShyCounts(bool childOrAbove, bool human, bool sameRoom) { return childOrAbove && human && sameRoom; }

        // EA adds Feeling Shy when no friend group was found and its unfiltered count reaches the threshold. Held back
        // (EA's own else branch runs) when the filtered count does not reach it.
        public static bool ShyHold(bool amongFriends, int eaCount, int filteredCount, int threshold)
        {
            return !amongFriends && threshold <= eaCount && filteredCount < threshold;
        }

        // ---- 3. evilfirelaugh ----
        // An Evil Sim away from home who already laughed (Fiendishly Delighted) does not react to the fire again; EA's
        // first test lets this Sim fall through to the panic.
        public static bool EvilFireSkip(bool evil, bool delighted, bool atHome) { return evil && delighted && !atHome; }

        // ---- 4. dancetargetexit ----
        // The end of one instrument's music leaves alone a dance to another instrument.
        public static bool DanceKeep(bool danceBase, bool toThisInstrument) { return danceBase && !toThisInstrument; }

        // ---- 5. interviewanims ----
        // After EA's LoopDel, no exit reason left = EA's not-interrupted branch ran (a trait was learned, no animation):
        // the other two branches end with an exit reason set.
        public static bool InterviewAsk(bool exitReason) { return !exitReason; }

        // ---- 7. heartbrokentravel ----
        // On a travel re-add EA builds the broadcaster on the heartbroken Sim. 0 = EA's path (not this case),
        // 1 = on the ex, who is here, 2 = none (the ex is not instantiated here).
        public static int HbTravel(bool travelReadd, bool addBroadcaster, bool holdsOne, bool exHere)
        {
            if (!travelReadd || !addBroadcaster || holdsOne) return 0;
            return exHere ? 1 : 2;
        }
    }
}
