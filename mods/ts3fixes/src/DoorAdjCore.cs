namespace Ts3Fixes
{
    // Game-independent rules of DoorAdj.cs (dooradjport / dooradjslot / dooradjsnap and their hh variants, docs/914),
    // checked offline by tools/selftest/dooradj.
    //
    // An object next to a door or arch (counter, stove, fridge, a chair) whose routing slot the Sim's plan refuses. The
    // rules say which failed plans count, which retry runs, and which slots may stand in for the one the game wanted.
    // Scope per switch pair: DoorSeatCore.Decide (plain switch = Sims the player does not control, hh = household and
    // selected Sims, each alone, humans only).
    public static class DoorAdjCore
    {
        public const int kRetryNone = 0, kRetryPort = 1, kRetrySlot = 2;

        // A failed plan is a case when it went to an object's routing slots, a door or arch stands within reach of one of
        // them, the plan did not fail on a locked portal and no Sim blocks it (a Sim moves away; blockeduse's rule).
        public static bool Kind(bool failed, bool slotRoute, int portalsNear, bool portalLocked, bool simBlocker)
        {
            return failed && slotRoute && portalsNear > 0 && !portalLocked && !simBlocker;
        }

        // A door or arch counts when it is within reach of a wanted slot (flat metres) and on its level.
        public static bool PortalNear(float flat, float dy, float reach)
        {
            return flat <= reach && System.Math.Abs(dy) <= 1f;
        }

        // Which retry comes next. Order: the same slot with the doors' keep-clear areas ignored at the destination (the
        // walk is the game's own plan), then another approach slot of the object. tried: retries already made (bits
        // 1 port, 2 slot). altSlots: the object has another approach slot on the same face. singleSlot: the caller wanted
        // one slot (a list caller reads the chosen slot's index and would refuse another slot).
        public static int Next(bool portOn, bool slotOn, int tried, bool singleSlot, int altSlots)
        {
            if (portOn && (tried & 1) == 0) return kRetryPort;
            if (slotOn && (tried & 2) == 0 && singleSlot && altSlots > 0) return kRetrySlot;
            return kRetryNone;
        }

        // Another routing slot may stand in for the wanted one when it serves the same face of the object: close to it,
        // facing the same way (the slots' forward vectors) and on its level. The Sim's use animation then starts a short
        // step from where the game wanted it (a clip at the portal).
        public static bool AltOk(float flat, float dy, float facingDot, float maxFlat)
        {
            return flat > 0.01f && flat <= maxFlat && System.Math.Abs(dy) <= 0.5f && facingDot >= 0.7f;
        }

        // dooradjjig (docs/914 §5): a use-time placement test of a temporary jig (umbrella upgrade, horse kick) that the
        // game refused. EA's own flag TestObjectPlacementBooleans.AllowInFrontOfDoors (0x200; EA sets it for the tomb trap
        // crossing, pushable statues, outdoor trash cans) lets the jig stand in a door's keep-clear area. Retried only
        // inside one of those scopes, for a refused test, with a door or arch within reach of the jig's position.
        public const uint kAllowInFrontOfDoors = 0x200u;

        public static bool JigCase(bool inScope, bool refused, uint options, int doorsNear)
        {
            return inScope && refused && (options & kAllowInFrontOfDoors) == 0 && doorsNear > 0;
        }

        public static uint WithDoorsAllowed(uint options) { return options | kAllowInFrontOfDoors; }

        // A locked door is never bypassed: a Sim the door is locked against is not let into the object's room, and a plan
        // the game answered "destination portal locked" keeps the game's answer.
        public static bool LockOk(bool sameRoom, bool lockedAgainst)
        {
            return sameRoom || !lockedAgainst;
        }
    }
}
