using System;
using Ts3Fixes;

// Offline checks of InvPutDownFloorCore (docs/2176): a model of EA's interaction-end put-away and its failure callback.
static class InvPutDownFloorTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    // One Sim holding an ICarryable on its home lot whose inventory refuses it; n interaction ends.
    // Returns the script errors thrown and whether the object left the hand.
    static int Ends(int n, bool on, bool floorWorks, out bool inHand)
    {
        int errors = 0;
        inHand = true;
        for (int k = 0; k < n && inHand; k++)
        {
            // PutDownCarriedObjects queues PutInInventory; it is refused; EA's PutDownFailed.Callback runs
            int act = InvPutDownFloorCore.Decide(inHand, true, true, true, true, false, on);
            if (act != InvPutDownFloorCore.kFix) { errors++; continue; }
            if (floorWorks) { inHand = false; continue; }
            // the floor put-down failed: the same callback, now for PutDownHeldObject
            if (InvPutDownFloorCore.Decide(inHand, false, true, true, true, false, on) == InvPutDownFloorCore.kNone) errors++;
        }
        return errors;
    }

    static int Main()
    {
        bool inHand;
        Check(Ends(5, false, true, out inHand) == 5 && inHand, "mutant (EA): an error at every interaction end, object kept in the hand");
        Check(Ends(5, true, true, out inHand) == 0 && !inHand, "fixed: put down on the floor, no error");
        Check(Ends(1, true, false, out inHand) == 1 && inHand, "floor put-down refused too: EA's error, once per failure, no loop");

        Check(InvPutDownFloorCore.Decide(false, true, true, true, true, false, true) == InvPutDownFloorCore.kNone, "object left the hand: EA's (no throw)");
        Check(InvPutDownFloorCore.Decide(true, false, true, true, true, false, true) == InvPutDownFloorCore.kNone, "not the inventory fallback: EA's");
        Check(InvPutDownFloorCore.Decide(true, true, false, true, true, false, true) == InvPutDownFloorCore.kNone, "not ICarryable: EA's");
        Check(InvPutDownFloorCore.Decide(true, true, true, false, true, false, true) == InvPutDownFloorCore.kNone, "pet: EA's");
        Check(InvPutDownFloorCore.Decide(true, true, true, true, false, false, true) == InvPutDownFloorCore.kNone, "no carry machine: EA's");
        Check(InvPutDownFloorCore.Decide(true, true, true, true, true, true, true) == InvPutDownFloorCore.kNone, "cancelled put-away (reset): EA's");
        Check(InvPutDownFloorCore.Decide(true, true, true, true, true, false, false) == InvPutDownFloorCore.kSeen, "switch off: counted only");
        Console.WriteLine("invputdownfloor: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
