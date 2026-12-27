namespace Ts3Fixes
{
    // emptypick2 and its household gate emptypick2hh (EmptyPick2.cs, docs/957): the game-independent rules, checked
    // offline by tools/selftest/emptypick2.
    public static class EmptyPick2Core
    {
        // How a pick fails when there is nothing to pick:
        //   kEmpty: RandomUtil.GetRandomObjectFromList on an empty list or array: ArgumentException("The list is empty.");
        //   kNullList: the same call on a list a helper returns as null for "none" (PetBed.GetSnuggleTargets):
        //     NullReferenceException inside RandomUtil, or the empty-list one;
        //   kIndexZero: `array[0]` on an empty array: IndexOutOfRangeException.
        public const int kEmpty = 0, kNullList = 1, kIndexZero = 2;
        public const string kEmptyMessage = "The list is empty.";

        // Is this exception the one an empty pick of this kind throws?
        public static bool Matches(int kind, string typeName, string message)
        {
            bool emptyList = typeName == "ArgumentException" && message == kEmptyMessage;
            switch (kind)
            {
                case kEmpty: return emptyList;
                case kNullList: return emptyList || typeName == "NullReferenceException";
                case kIndexZero: return typeName == "IndexOutOfRangeException";
            }
            return false;
        }

        // Does the fix act for this Sim? Off: never. On: NPCs (and actorless callbacks) always; household and selected
        // Sims only with emptypick2hh.
        public static bool Acts(bool on, bool hhOn, bool playerSim) { return on && (hhOn || !playerSim); }

        // Take EA's own "nothing picked" path instead of rethrowing? Only for the exception an empty pick throws, when
        // the list the pick read is empty right now (re-read in the catch, before anything else runs), and the
        // switch acts for this Sim.
        public static bool Take(bool acts, bool shapeMatches, bool sourceEmptyNow) { return acts && shapeMatches && sourceEmptyNow; }
    }
}
