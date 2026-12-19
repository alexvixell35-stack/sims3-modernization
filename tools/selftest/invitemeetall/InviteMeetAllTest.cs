using System;
using Ts3Fixes;

// Offline self-check of InviteMeetAllCore (docs/2128).
static class InviteMeetAllTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }
    static int D(bool on, bool hhOn, bool hh, bool waiting, bool callerOn, bool inviteeOn)
    {
        return InviteMeetAllCore.Decide(on, hhOn, hh, true, true, false, waiting, callerOn, inviteeOn);
    }

    static void Main()
    {
        Check(D(true, false, false, true, true, true) == InviteMeetAllCore.kAdvance, "on, NPC caller, stuck sibling: meet-up");
        Check(D(true, true, true, true, true, true) == InviteMeetAllCore.kAdvance, "on + hh, player caller: meet-up");
        Check(D(true, false, true, true, true, true) == InviteMeetAllCore.kWould, "on, hh off, player caller: would");
        Check(D(false, true, false, true, true, true) == InviteMeetAllCore.kWould, "off: would");
        Check(D(true, true, true, true, true, false) == InviteMeetAllCore.kNone, "invitee not on the lot: EA (its own arrival advances it)");
        Check(D(true, true, true, true, false, true) == InviteMeetAllCore.kNone, "caller not on the lot: EA");
        Check(D(true, true, true, false, true, true) == InviteMeetAllCore.kNone, "sibling already past BothGoToLot: EA");
        Check(InviteMeetAllCore.Decide(true, true, true, false, true, false, true, true, true) == InviteMeetAllCore.kNone, "other caller: EA");
        Check(InviteMeetAllCore.Decide(true, true, true, true, false, false, true, true, true) == InviteMeetAllCore.kNone, "other lot: EA");
        Check(InviteMeetAllCore.Decide(true, true, true, true, true, true, true, true, true) == InviteMeetAllCore.kNone, "exited: EA");
        Console.WriteLine(sFails == 0 ? "invitemeetall selftest: ok" : "invitemeetall selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
