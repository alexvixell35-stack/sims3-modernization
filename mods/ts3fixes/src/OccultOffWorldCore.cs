namespace Ts3Fixes
{
    // Game-independent rule of occultoffworld (OccultOffWorld.cs, docs/2094). Self-check: tools/selftest/occultoffworld.
    // EA's OccultVampire.OnRemoval / OccultWerewolf.OnRemoval skip their SimDescription-level cleanup when the Sim is not
    // instantiated (CreatedSim null). This file decides what the hook does after EA's body.
    public static class OccultOffWorldCore
    {
        public const int kNone = 0;   // nothing to do (instantiated: EA's body did it; or nothing left behind)
        public const int kFix = 1;    // switch on: do the cleanup EA skipped
        public const int kWould = 2;  // switch off: count only

        // offWorld: CreatedSim was null when EA's OnRemoval started; leftover: EA left something behind (trait, food,
        // fangs, night modifiers, or a held listener).
        // mutant: ["instantiated too","if (!offWorld || !leftover) return kNone;","if (!leftover) return kNone;"]
        // mutant: ["fix when off","return on ? kFix : kWould;","return kFix;"]
        public static int Decide(bool on, bool offWorld, bool leftover)
        {
            if (!offWorld || !leftover) return kNone;
            return on ? kFix : kWould;
        }

        // The favorite food to restore (EA's instantiated branch: VampireFood -> OccultManager.PreviousFavoriteFood);
        // -1 = leave it.
        // mutant: ["any food replaced","if (current != vampireFood) return -1;",""]
        public static int FoodToRestore(int current, int vampireFood, int previous)
        {
            if (current != vampireFood) return -1;
            return previous;
        }
    }
}
