using System;
using Ts3Fixes;

// Offline checks of DoorAdjCore (dooradjport / dooradjslot / dooradjsnap, docs/914): which failed slot plans count,
// the retry order, which slots may stand in, and the door-lock rule.
static class DoorAdjTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Kind(failed, slotRoute, portalsNear, portalLocked, simBlocker)
        Check(DoorAdjCore.Kind(true, true, 1, false, false), "failed slot plan with a door near: case");
        Check(!DoorAdjCore.Kind(false, true, 1, false, false), "plan succeeded: no case");
        Check(!DoorAdjCore.Kind(true, false, 1, false, false), "no slot destination (Go Here, a point): no case");
        Check(!DoorAdjCore.Kind(true, true, 0, false, false), "no door near: no case");
        Check(!DoorAdjCore.Kind(true, true, 2, true, false), "locked portal: the game's answer stays");
        Check(!DoorAdjCore.Kind(true, true, 1, false, true), "a Sim blocks: no case");

        // PortalNear(flat, dy, reach)
        Check(DoorAdjCore.PortalNear(1.2f, 0f, 1.5f), "door 1.2 m from the slot: near");
        Check(DoorAdjCore.PortalNear(1.5f, 0.5f, 1.5f), "at the reach edge, half a metre up: near");
        Check(!DoorAdjCore.PortalNear(1.6f, 0f, 1.5f), "beyond reach: not near");
        Check(!DoorAdjCore.PortalNear(0.5f, 3f, 1.5f), "other level: not near");

        // Next(portOn, slotOn, tried, singleSlot, altSlots)
        Check(DoorAdjCore.Next(true, true, 0, true, 2) == DoorAdjCore.kRetryPort, "port first");
        Check(DoorAdjCore.Next(true, true, 1, true, 2) == DoorAdjCore.kRetrySlot, "then another slot");
        Check(DoorAdjCore.Next(true, true, 3, true, 2) == DoorAdjCore.kRetryNone, "both tried: done");
        Check(DoorAdjCore.Next(false, true, 0, true, 1) == DoorAdjCore.kRetrySlot, "slot alone");
        Check(DoorAdjCore.Next(false, true, 0, false, 3) == DoorAdjCore.kRetryNone, "list caller: no other slot");
        Check(DoorAdjCore.Next(false, true, 0, true, 0) == DoorAdjCore.kRetryNone, "no other slot on that face");
        Check(DoorAdjCore.Next(false, false, 0, true, 3) == DoorAdjCore.kRetryNone, "both off: nothing");
        Check(DoorAdjCore.Next(true, false, 1, true, 3) == DoorAdjCore.kRetryNone, "port tried, slot off: nothing");

        // AltOk(flat, dy, facingDot, maxFlat)
        Check(DoorAdjCore.AltOk(0.6f, 0f, 1f, 1f), "same face, 0.6 m: may stand in");
        Check(!DoorAdjCore.AltOk(0f, 0f, 1f, 1f), "the same spot: not another slot");
        Check(!DoorAdjCore.AltOk(1.2f, 0f, 1f, 1f), "too far");
        Check(!DoorAdjCore.AltOk(0.6f, 0f, 0f, 1f), "another face (90 degrees)");
        Check(!DoorAdjCore.AltOk(0.6f, 0f, -1f, 1f), "the back");
        Check(!DoorAdjCore.AltOk(0.6f, 0.8f, 1f, 1f), "another height");

        // LockOk(sameRoom, lockedAgainst)
        Check(DoorAdjCore.LockOk(true, true), "already in the room: no door to pass");
        Check(DoorAdjCore.LockOk(false, false), "room open to the Sim");
        Check(!DoorAdjCore.LockOk(false, true), "room locked against the Sim: never bypassed");

        // JigCase(inScope, refused, options, doorsNear) and the flag
        Check(DoorAdjCore.JigCase(true, true, 0x10u, 1), "umbrella upgrade jig refused by a door: case");
        Check(!DoorAdjCore.JigCase(false, true, 0x10u, 1), "outside the two scopes (build mode, any other caller): no case");
        Check(!DoorAdjCore.JigCase(true, false, 0x10u, 1), "test passed: no case");
        Check(!DoorAdjCore.JigCase(true, true, 0x210u, 1), "caller already allows doors: no case");
        Check(!DoorAdjCore.JigCase(true, true, 0x40u, 0), "no door near: no case");
        Check(DoorAdjCore.WithDoorsAllowed(0x40u) == 0x240u, "flag added, other options kept");
        Check(DoorAdjCore.WithDoorsAllowed(0x200u) == 0x200u, "flag already set: unchanged");

        Console.WriteLine("dooradj selftest: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
