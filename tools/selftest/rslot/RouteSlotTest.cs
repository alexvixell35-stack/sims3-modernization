using System;
using Ts3Fixes;

// Offline checks of RouteSlotCore (rslotfull / rslotclaim / rslotnear, docs/981): EA's part weights and their order,
// the full-object rule, the claim match by name and place, and when a bed's by-air preference is dropped.
static class RouteSlotTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // EA's weights in EA's test order
        Check(RouteSlotCore.Weight(true, true, true) == 0f, "in use beats everything: 0");
        Check(RouteSlotCore.Weight(false, true, true) == 250f, "claimed preferred part: 250 (claim tested first, EA)");
        Check(RouteSlotCore.Weight(false, false, true) == 1000f, "preferred free part: 1000");
        Check(RouteSlotCore.Weight(false, false, false) == 500f, "other free part: 500");
        Check(RouteSlotCore.Weight(false, true, false) < RouteSlotCore.Weight(false, false, false), "a claimed part loses to any free part");

        // the own-walk case: the walker's own target (preferred) claimed by itself loses to the other side
        Check(RouteSlotCore.MovesWeight(false, true, false, true), "own walk removed from the claim: the preferred part goes 250 -> 1000");
        Check(RouteSlotCore.MovesWeight(false, false, true, false), "missed walker found: 500 -> 250");
        Check(!RouteSlotCore.MovesWeight(true, true, false, false), "a part in use stays 0 either way");
        Check(RouteSlotCore.Differs(true, false) && RouteSlotCore.Differs(false, true) && !RouteSlotCore.Differs(true, true), "differs");

        // Full(parts, inUse, walkerInPart)
        Check(RouteSlotCore.Full(2, 2, false), "both bed sides taken by others: full");
        Check(RouteSlotCore.Full(1, 1, false), "one seat taken: full");
        Check(!RouteSlotCore.Full(2, 1, false), "one side free: not full");
        Check(!RouteSlotCore.Full(2, 2, true), "the walker holds a part itself: EA's way");
        Check(!RouteSlotCore.Full(0, 0, false), "no parts: EA's way");
        Check(RouteSlotCore.Full(3, 4, false), "more taken than counted (shared parts): full");

        // Claims(sameSlot, dist2)
        Check(RouteSlotCore.Claims(true, 0f), "same slot, same place: claim");
        Check(RouteSlotCore.Claims(true, 0.25f), "0.5 m off: claim (edge)");
        Check(!RouteSlotCore.Claims(true, 0.2501f), "past 0.5 m: another piece's same-named slot, no claim");
        Check(!RouteSlotCore.Claims(false, 0f), "other slot name: no claim");
        Check(!RouteSlotCore.Claims(true, float.NaN), "NaN distance: no claim");
        Check(!RouteSlotCore.Claims(true, -1f), "negative distance: no claim");

        // NearDrop(bed, directed, preferredIsAirNearest, freeParts)
        Check(RouteSlotCore.NearDrop(true, false, true, 2), "own bed pick, by-air side, two free sides: dropped");
        Check(!RouteSlotCore.NearDrop(true, true, true, 2), "player's order: kept");
        Check(!RouteSlotCore.NearDrop(false, false, true, 2), "a seat: kept (may be next to a partner)");
        Check(!RouteSlotCore.NearDrop(true, false, false, 2), "preference other than the by-air nearest (a click, a pet shoo): kept");
        Check(!RouteSlotCore.NearDrop(true, false, true, 1), "one free side: nothing to choose, kept");

        // ListFilter(slots, claimed, preferredSet)
        Check(RouteSlotCore.ListFilter(3, 1, false), "one of three slots claimed: the other two are planned");
        Check(RouteSlotCore.ListFilter(2, 1, false), "one of two claimed: the free one");
        Check(!RouteSlotCore.ListFilter(3, 3, false), "every slot claimed: EA's whole list");
        Check(!RouteSlotCore.ListFilter(3, 0, false), "nothing claimed: EA's list");
        Check(!RouteSlotCore.ListFilter(3, 1, true), "a preferred slot (the caller's pick): EA's weights");

        // HideOnePlan(freeParts)
        Check(RouteSlotCore.HideOnePlan(2) && RouteSlotCore.HideOnePlan(5), "two or more free parts: one plan");
        Check(!RouteSlotCore.HideOnePlan(1) && !RouteSlotCore.HideOnePlan(0), "one or no free part: EA's loop");

        Console.WriteLine("rslot selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
