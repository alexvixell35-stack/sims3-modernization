namespace Ts3Fixes
{
    // doorgenholdswap (docs/899, tuning kDoorGenHoldSwap, off): whose method is one entry of a lot's portal handler list
    // (Lot.mOnPortalPathPlanHandler)? DoorGenHold and DoorShare's lot test both ask here (Fixes.DgHandlerKind).
    // The bug (combo-1211 soak, also v0.3.4): DoorGenHold read the entry's class and name. A header swap moves the method's
    // class word (docs/576 §1), so with portalask's swap of Sim.OnPortalPathPlan (shipped on since v0.3.4) the game's own
    // handler read as "PaPlanHook.OnPortalPathPlan", an unknown handler, and every lot was held out of the door memo whole.
    // Rule with the switch on, by method identity (the MonoMethod the delegate points at; a swap never moves it):
    //  - EA's Sim handler: Sim.OnPortalPathPlan's method, static (no target), and its body is EA's (not swapped) or our own
    //    swap's (Fixes.Patch recorded it: portalask, which only adds "locked" for portals DoorShare already calls special);
    //  - EA's privacy handler: PrivacySituation.OnPortalPathPlan's method on a situation object, not swapped by anybody;
    //  - anything else holds the lot whole: a mod's handler, either EA method swapped by a mod, and an own swap of the
    //    privacy handler (the room rule of docs/729 was read from EA's body only).
    // Switch off: v0.3.4's class-and-name read, unchanged.
    public static class DoorGenSwapCore
    {
        public const int kEaSim = 0, kEaPrivacy = 1, kOther = 2;

        // [9250] entries read as EA's Sim handler through our own swap (the fixed case), [9251] the same, not swapped,
        // [9252] EA privacy handler entries, [9253] other entries (the lot is held whole), [9254] of those: an EA method
        // somebody else swapped, or EA's Sim method with a target, [9255] lots whose hold changed at a read, [9256] errors.
        public const int kCntOwnSwap = 9250, kCntPlain = 9251, kCntPrivacy = 9252, kCntOther = 9253, kCntForeign = 9254, kCntChanged = 9255, kCntErrors = 9256;

        // namedSim / namedPrivacy: the entry's method reads as class Sim / PrivacySituation with the name OnPortalPathPlan.
        // simMethod / privacyMethod: the entry's method is that MonoMethod. unswapped: its body is the class's own.
        // ownSwap: our Patch swapped it and nobody swapped it again.
        public static int Entry(bool swapOn, bool hasTarget, bool simMethod, bool privacyMethod, bool unswapped, bool ownSwap, bool namedSim, bool namedPrivacy)
        {
            if (!swapOn) return namedSim ? kEaSim : namedPrivacy ? kEaPrivacy : kOther;
            if (simMethod) return !hasTarget && (unswapped || ownSwap) ? kEaSim : kOther;
            if (privacyMethod) return hasTarget && unswapped ? kEaPrivacy : kOther;
            return kOther;
        }

        // the counter slot of one entry read with the switch on
        public static int Slot(int kind, bool ownSwap) { return kind == kEaSim ? (ownSwap ? kCntOwnSwap : kCntPlain) : kind == kEaPrivacy ? kCntPrivacy : kCntOther; }

        // an EA method that did not pass: counted on top of kCntOther
        public static bool Foreign(int kind, bool simMethod, bool privacyMethod) { return kind == kOther && (simMethod || privacyMethod); }
    }
}
