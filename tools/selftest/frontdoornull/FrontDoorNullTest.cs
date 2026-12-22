using System;
using Ts3Fixes;

// Offline self-check of FrontDoorNullCore (docs/698): which Lot.GetFrontDoor exits are EA's uncached "no door".
static class FrontDoorNullTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; Console.WriteLine("FAIL " + what); } }
    static int D(bool on, bool hh, bool ov, bool nul, bool val, bool calc, bool ovSet, bool hhLot, bool gate)
    { return FrontDoorNullCore.Decide(on, hh, ov, nul, val, calc, ovSet, hhLot, gate); }

    static void Main()
    {
        // the bug: calculated / default ask, search found nothing, flag clear, no door stored
        Check(D(true, false, false, true, false, false, false, false, false) == FrontDoorNullCore.kCache, "uncached null is cached");
        Check(D(false, false, false, true, false, false, false, false, false) == FrontDoorNullCore.kWould, "switch off: would");
        // EA's own exits are left alone
        Check(D(true, true, true, true, false, false, false, false, false) == FrontDoorNullCore.kLeave, "override ask: EA caches its null");
        Check(D(true, true, false, false, false, false, false, false, false) == FrontDoorNullCore.kLeave, "a door found");
        Check(D(true, true, false, true, true, false, false, false, false) == FrontDoorNullCore.kLeave, "flag already set (EA's early null)");
        Check(D(true, true, false, true, false, true, false, false, false) == FrontDoorNullCore.kLeave, "a calculated door stored");
        Check(D(true, true, false, true, false, false, true, false, false) == FrontDoorNullCore.kLeave, "an override door stored");
        // runtime state and household
        Check(D(true, true, false, true, false, false, false, false, true) == FrontDoorNullCore.kGate, "gate lot left to EA");
        Check(D(false, false, false, true, false, false, false, false, true) == FrontDoorNullCore.kGate, "gate lot, off: not counted as would");
        Check(D(true, false, false, true, false, false, false, true, false) == FrontDoorNullCore.kHousehold, "household lot without hh");
        Check(D(true, true, false, true, false, false, false, true, false) == FrontDoorNullCore.kCache, "household lot with hh");
        Check(D(false, true, false, true, false, false, false, true, false) == FrontDoorNullCore.kWould, "hh alone does nothing");
        // the answer EA gives from its flag
        Check(FrontDoorNullCore.CachedNullAnswer(false, true, false, false), "cached answer");
        Check(!FrontDoorNullCore.CachedNullAnswer(true, true, false, false), "override ask is not ours");
        Check(!FrontDoorNullCore.CachedNullAnswer(false, false, false, false), "flag clear: a search");
        Check(!FrontDoorNullCore.CachedNullAnswer(false, true, true, false), "a stored door");
        Console.WriteLine(sFails == 0 ? "frontdoornull selftest: ok" : "frontdoornull selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
