namespace Ts3Fixes
{
    // Game-independent rules of the reaction and behaviour fixes (Reactions.cs, docs/2029). Self-check: tools/selftest/reactions.
    public static class ReactionsCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        // mutant: ["reactions: base switch takes household Sims", "return on && (hhOn || !player);", "return on;"]
        // mutant: ["reactions: hh switch alone acts", "return on && (hhOn || !player);", "return (on || hhOn) && (hhOn || !player);"]
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // ---- 1. vampiredangeronenter ----
        // The danger reaction goes with Hunted being added (EA's enter callback), not with it being removed (EA's exit).
        // mutant: ["vampiredangeronenter: reacts on exit (EA)", "return !hadHunted && hasHunted;", "return hadHunted && !hasHunted;"]
        // mutant: ["vampiredangeronenter: reacts again while Hunted stays", "return !hadHunted && hasHunted;", "return hasHunted;"]
        public static bool VampReact(bool hadHunted, bool hasHunted) { return !hadHunted && hasHunted; }

        // ---- 2. shycountfilter ----
        // A Sim below friend status counts toward Feeling Shy as EA's Loner test (TooManyPeople) counts a Sim nearby:
        // child or older, human, in the Shy Sim's room.
        // mutant: ["shycountfilter: babies and toddlers counted", "return childOrAbove && human && sameRoom;", "return human && sameRoom;"]
        // mutant: ["shycountfilter: another room counted", "return childOrAbove && human && sameRoom;", "return childOrAbove && human;"]
        // mutant: ["shycountfilter: non-humans counted", "return childOrAbove && human && sameRoom;", "return childOrAbove && sameRoom;"]
        public static bool ShyCounts(bool childOrAbove, bool human, bool sameRoom) { return childOrAbove && human && sameRoom; }

        // EA adds Feeling Shy when no friend group was found and its unfiltered count reaches the threshold. Held back
        // (EA's own else branch runs) when the filtered count does not reach it.
        public static bool ShyHold(bool amongFriends, int eaCount, int filteredCount, int threshold)
        {
            // mutant: ["shycountfilter: held among friends", "return !amongFriends && threshold <= eaCount && filteredCount < threshold;", "return threshold <= eaCount && filteredCount < threshold;"]
            // mutant: ["shycountfilter: held when EA would not add it", "return !amongFriends && threshold <= eaCount && filteredCount < threshold;", "return !amongFriends && filteredCount < threshold;"]
            // mutant: ["shycountfilter: held at the threshold", "filteredCount < threshold;", "filteredCount <= threshold;"]
            return !amongFriends && threshold <= eaCount && filteredCount < threshold;
        }

        // ---- 3. evilfirelaugh ----
        // An Evil Sim away from home who already laughed (Fiendishly Delighted) does not react to the fire again; EA's
        // first test lets this Sim fall through to the panic.
        // mutant: ["evilfirelaugh: skipped at home", "return evil && delighted && !atHome;", "return evil && delighted;"]
        // mutant: ["evilfirelaugh: skipped before the laugh", "return evil && delighted && !atHome;", "return evil && !atHome;"]
        // mutant: ["evilfirelaugh: skipped for any Sim", "return evil && delighted && !atHome;", "return delighted && !atHome;"]
        public static bool EvilFireSkip(bool evil, bool delighted, bool atHome) { return evil && delighted && !atHome; }

        // ---- 4. dancetargetexit ----
        // The end of one instrument's music leaves alone a dance to another instrument.
        // mutant: ["dancetargetexit: dance to this instrument kept", "return danceBase && !toThisInstrument;", "return danceBase;"]
        // mutant: ["dancetargetexit: not only instrument dances", "return danceBase && !toThisInstrument;", "return !toThisInstrument;"]
        public static bool DanceKeep(bool danceBase, bool toThisInstrument) { return danceBase && !toThisInstrument; }

        // ---- 5. interviewanims ----
        // After EA's LoopDel, no exit reason left = EA's not-interrupted branch ran (a trait was learned, no animation):
        // the other two branches end with an exit reason set.
        // mutant: ["interviewanims: asks after a cancel", "return !exitReason;", "return true;"]
        public static bool InterviewAsk(bool exitReason) { return !exitReason; }

        // ---- 7. heartbrokentravel ----
        // On a travel re-add EA builds the broadcaster on the heartbroken Sim. 0 = EA's path (not this case),
        // 1 = on the ex, who is here, 2 = none (the ex is not instantiated here).
        public static int HbTravel(bool travelReadd, bool addBroadcaster, bool holdsOne, bool exHere)
        {
            // mutant: ["heartbrokentravel: overwrites a held broadcaster", "if (!travelReadd || !addBroadcaster || holdsOne) return 0;", "if (!travelReadd || !addBroadcaster) return 0;"]
            // mutant: ["heartbrokentravel: acts off travel", "if (!travelReadd || !addBroadcaster || holdsOne) return 0;", "if (!addBroadcaster || holdsOne) return 0;"]
            // mutant: ["heartbrokentravel: acts with no broadcaster", "if (!travelReadd || !addBroadcaster || holdsOne) return 0;", "if (!travelReadd || holdsOne) return 0;"]
            // mutant: ["heartbrokentravel: on the ex who is not here", "return exHere ? 1 : 2;", "return 1;"]
            if (!travelReadd || !addBroadcaster || holdsOne) return 0;
            return exHere ? 1 : 2;
        }
    }
}
