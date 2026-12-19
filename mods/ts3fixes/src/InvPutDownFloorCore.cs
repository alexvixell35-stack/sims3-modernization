namespace Ts3Fixes
{
    // Game-independent rule of InvPutDownFloor.cs (docs/2176). Self-check: tools/selftest/invputdownfloor.
    public static class InvPutDownFloorCore
    {
        public const int kNone = 0, kSeen = 1, kFix = 2;

        // EA's InteractionQueue+PutDownFailed.Callback ran for a hidden put-away EA queued at an interaction end.
        // inHand: the object is still the Sim's right-hand object (EA's own throw test is obj.Parent == s).
        // inventoryTry: the failed put-away was EA's PutInInventory fallback (not ICustomCarryable's own put-down and not
        // PutDownHeldObject, so a failed floor put-down always reaches EA's error and nothing loops).
        // carryable: the object is ICarryable, the objects EA's next branch already puts down with PutDownHeldObject.
        // human: a live human Sim (CarrySystem only; pets keep EA's path). carryMachine: PutDownHeldObject's own test.
        // cancelled: the put-away was cancelled (a reset or a queue clear), not refused: EA's path.
        public static int Decide(bool inHand, bool inventoryTry, bool carryable, bool human, bool carryMachine, bool cancelled, bool on)
        {
            if (!inHand || !inventoryTry || !carryable || !human || !carryMachine || cancelled) return kNone;
            return on ? kFix : kSeen;
        }
    }
}
