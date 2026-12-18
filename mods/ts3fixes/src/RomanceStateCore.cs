namespace Ts3Fixes
{
    // Game-independent rules of romancestate / romancestatehh (RomanceState.cs, docs/2083). Self-check: tools/selftest/romancestate.
    public static class RomanceStateCore
    {
        // What the one pass after a world load does: 0 = count only (both switches off), 1 = EA's per-relationship repair
        // for pairs with no household Sim (romancestate), 2 = EA's whole pass EnsureRomanceVisibilityStatesForRomanticLtrs,
        // household couples included (romancestatehh).
        public const int kCount = 0, kNpc = 1, kAll = 2;
        // mutant: ["hh ignored","if (onHh) return kAll;",""]
        public static int Mode(bool on, bool onHh)
        {
            if (onHh) return kAll;
            return on ? kNpc : kCount;
        }

        // One romantic pair in the census. 0 = nothing to do (not romantic, or EA's state is there), 1 = repair it here,
        // 2 = would repair (counted, switch off), 3 = left to EA's whole pass or kept (a household, selected or unknown-scope
        // Sim is in it and only romancestate is on).
        public const int kEa = 0, kMake = 1, kWould = 2, kKept = 3;
        // mutant: ["state ignored","|| hasState","|| false"]
        // mutant: ["player made","if (player) return kKept;",""]
        public static int Decide(bool romantic, bool hasState, bool player, int mode)
        {
            if (!romantic || hasState) return kEa;
            if (mode == kAll) return kKept;     // EA's own pass makes it
            if (player) return kKept;
            return mode == kNpc ? kMake : kWould;
        }

        // Clean Slate (RomanceVisibilityState.ExecuteCleanSlateBehavior): EA calls Cleanup() on the spouse relationship's
        // state with no null check. true = make EA's state first (romancestatehh on, a spouse relationship without one).
        // mutant: ["always","&& !hasState",""]
        public static bool SlateNeedsState(bool hasSpouseRel, bool hasState, bool onHh)
        {
            return onHh && hasSpouseRel && !hasState;
        }
    }
}
