using System;

namespace Ts3Fixes
{
    // Game-independent rules of StandWaitLane.cs (docs/686 §7c), checked offline by tools/selftest/standwaitlane.
    //
    // A blocked stand-and-wait cycle whose replan failed "destination portal locked" while no lock answered (no door the
    // plan locked, no locked callback answer in this wait) is the native lane-end shape of §7a: a Sim standing on a lane end
    // of the door closes that door to every plan, with or without people. The Sims standing there are then the wait's
    // blockers, which the game's own door asks to step away (Door.DoAdditionalLaneChecks, only when a Sim arrives at a door
    // after a plan that succeeded) and which standwaitfix pushes as it pushes any blocker (StandWaitCore.Decide).
    public static class StandWaitLaneCore
    {
        public const int kTake = 0, kSelf = 1, kWalking = 2, kPlayerOrder = 3, kPrivacy = 4;
        public static readonly string[] kHolderNames = { "taken", "self", "walking", "on a player's order", "in a privacy situation" };

        // True when the cycle is the lane-end shape: a "destination portal locked" replan, no door locked during the plan,
        // no locked callback answer since the wait began, and the nearest portal is a door (the class whose lane rule this is).
        public static bool Applies(bool portalLocked, int lockedDoors, bool answerInWait, bool isDoor)
        {
            return portalLocked && lockedDoors == 0 && !answerInWait && isDoor;
        }

        // Whether a Sim within the door's 0.5 m of a lane end is taken as a blocker.
        //   walking: it routes and is not itself in a blocked wait (it is passing; the door's own rule skips routing Sims);
        //   playerOrder: its running interaction is the player's order (never redirected, not even to step aside);
        //   privacy: it is the Sim of a privacy situation (a bathroom in use is never entered or emptied by this rule).
        public static int Holder(bool self, bool walking, bool playerOrder, bool privacy)
        {
            if (self) return kSelf;
            if (privacy) return kPrivacy;
            if (playerOrder) return kPlayerOrder;
            if (walking) return kWalking;
            return kTake;
        }
    }
}
