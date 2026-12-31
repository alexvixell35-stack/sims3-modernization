namespace Ts3Fixes
{
    // portalask (docs/987 §2): the game-independent rule, shared with tools/selftest/portalask.
    // The route planner asks Sim.OnPortalPathPlan once per portal crossing it considers. EA's handler asks the portal owner's
    // own rule only for Door, FirefighterPole, IBoxStall, IHorseJump and ElevatorDoors; two script-added portals refuse Sims
    // at the crossing (OnPortalStart) that the plan lets through:
    //  - StaircaseSpiral: its human portal carries HumanAgeMask (toddlers too) but OnPortalStart, Use.Test and
    //    StaircaseSpiral.IsAllowedThrough refuse ToddlerOrBelow (and horses, wild animals): the toddler walks to the stair,
    //    the route ends there with PortalFailure and it replans the same path.
    //  - SlidingBookcase: OnPortalStart refuses a Sim that cannot open it (CanOpenBookcase: not of the lot's household and
    //    never inspected it) when it comes from the front side, plays a route failure and the route ends; the plan used it.
    // The fix answers "locked" in the planner for exactly those crossings, so the plan takes another way or fails at once.
    public static class PortalAskCore
    {
        public const int kNone = 0, kSpiral = 1, kBookcase = 2;

        // kind: the portal owner's kind; refused: the owner's own refusal for this Sim (spiral: IsAllowedThrough ==
        // DoorRestriction; bookcase: !CanOpenBookcase); fromFront / toBack: the asked crossing goes from the bookcase's front
        // room into its back room (both room ids must match; an unknown room is -1 and never matches); exempt: a household,
        // selected or unknown-scope Sim (HouseholdExempt); on / hhOn: portalask / portalaskhh.
        // Returns true when the crossing is one the portal refuses at its start (counted with the switch off too).
        public static bool Refused(int kind, bool refused, int roomFrom, int roomTo, int frontRoom, int backRoom)
        {
            if (!refused) return false;
            if (kind == kSpiral) return true;
            if (kind == kBookcase) return frontRoom >= 0 && backRoom >= 0 && frontRoom != backRoom && roomFrom == frontRoom && roomTo == backRoom;
            return false;
        }

        // #923 review: the plan hook also runs on a route worker, where Fixes.HouseholdExempt (which asks native once and reads the
        // switch table) must not run. On a worker the exemption is the plain player check of the Sim (household, selected or
        // unknown scope), computed without the native ask; on the sim thread it is HouseholdExempt.
        public static bool ExemptFor(bool onWorker, bool playerSim, bool householdExempt) { return onWorker ? playerSim : householdExempt; }

        // Lock it in the plan? Only an unlocked answer is ever changed (never unlocks).
        public static bool Lock(bool refusedHere, bool alreadyLocked, bool exempt, bool on, bool hhOn)
        {
            if (!refusedHere || alreadyLocked || !on) return false;
            return !exempt || hhOn;
        }
    }
}
