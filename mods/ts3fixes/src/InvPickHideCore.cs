namespace Ts3Fixes
{
    // Game-independent rules of InvPickHide.cs (docs/2175). Self-check: tools/selftest/invpickhide.
    public static class InvPickHideCore
    {
        // GameObject.FlagField bits SetHiddenFlags writes (HiddenFlagsFootprint, HiddenFlagsModel, HiddenFlagsDarkLot).
        public const int kFootprint = 0x200, kModel = 0x400, kDarkLot = 0x2000;
        public const int kHiddenBits = kFootprint | kModel | kDarkLot;

        // What the hook does after EA's pick-up threw (a reset arrives as ResetException at the clip's yield).
        public const int kNone = 0, kSeen = 1, kFix = 2;

        // threw: EA's method did not return. hiddenAdded: the object's saved hidden bits differ from the ones it had before the
        // call (EA's SetHiddenFlags(Everything) ran, its SetHiddenFlags(Nothing) did not). lost: the object left the Sim's
        // inventory and is now in no inventory and in no Sim's hand. Off, or a household Sim without hh: count only.
        public static int Decide(bool threw, bool hiddenAdded, bool lost, bool on, bool hhOn, bool playerSim)
        {
            if (!threw || (!hiddenAdded && !lost)) return kNone;
            if (!on || (playerSim && !hhOn)) return kSeen;
            return kFix;
        }

        // The hidden bits differ from the ones taken before EA's call.
        public static bool HiddenAdded(int before, int now) { return (before & kHiddenBits) != (now & kHiddenBits); }

        // The SetHiddenFlags value (Sims3.SimIFace.HiddenFlags: Model 1, Footprint 2, Darklot 4) that gives back the saved bits.
        public static uint ToHiddenFlags(int flagBits)
        {
            uint h = 0;
            if ((flagBits & kModel) != 0) h |= 1u;
            if ((flagBits & kFootprint) != 0) h |= 2u;
            if ((flagBits & kDarkLot) != 0) h |= 4u;
            return h;
        }

        // Out of the inventory and out of the hand: the object was in the Sim's inventory before the call, is in none now, and has no
        // parent (EA's reset only sees objects still parented to the Sim).
        public static bool Lost(bool wasInSimInventory, bool inAnInventory, bool hasParent, bool destroyed)
        {
            return wasInSimInventory && !inAnInventory && !hasParent && !destroyed;
        }
    }
}
