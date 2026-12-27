using System;
using Ts3Fixes;

// Offline checks of BathTwinCore (bathtwin, docs/953).
static class BathTwinTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // Decide(on, inScope, facility, human, autonomous, found)
        Check(BathTwinCore.Candidate(false) && !BathTwinCore.Candidate(true), "free twin search: only objects outside the locked room are candidates (#914)");
        Check(BathTwinCore.Decide(true, true, true, true, true, true) == BathTwinCore.kGo, "turned away, free twin: go");
        Check(BathTwinCore.Decide(false, true, true, true, true, true) == BathTwinCore.kWould, "off: would");
        Check(BathTwinCore.Decide(true, false, true, true, true, true) == BathTwinCore.kExempt, "household without bathtwinhh: exempt");
        Check(BathTwinCore.Decide(true, true, true, true, false, true) == BathTwinCore.kOrder, "player's order: never redirected");
        Check(BathTwinCore.Decide(false, false, true, true, false, true) == BathTwinCore.kOrder, "player's order counted even when off");
        Check(BathTwinCore.Decide(true, true, true, true, true, false) == BathTwinCore.kNoFree, "no free twin (or only behind a locked door): EA's way");
        Check(BathTwinCore.Decide(true, true, false, true, true, true) == BathTwinCore.kNone, "not a bathroom fixture: left alone");
        Check(BathTwinCore.Decide(true, true, true, false, true, true) == BathTwinCore.kNone, "pets and horses: left alone");
        // Kind(lswBath, allInOne, sonic, interactionName)
        Check(BathTwinCore.Kind(true, false, false, "UseToilet") == BathTwinCore.kKindLsw, "toilet / sink / shower / bath: lineswitch's kinds");
        Check(BathTwinCore.Kind(false, true, false, "UseAllInOneBathroom") == BathTwinCore.kKindAllInOne, "all-in-one bathroom use: handled");
        Check(BathTwinCore.Kind(false, false, true, "QuickieCleanse") == BathTwinCore.kKindSonic, "sonic shower quickie cleanse: handled");
        Check(BathTwinCore.Kind(false, false, true, "PowerCleanse") == BathTwinCore.kKindSonic, "sonic shower power cleanse: handled");
        Check(BathTwinCore.Kind(false, true, false, "PutOutSelf") == BathTwinCore.kKindNone, "all-in-one put out self (on fire): never redirected");
        Check(BathTwinCore.Kind(false, true, false, "RepairAllInOneBathroom") == BathTwinCore.kKindNone, "all-in-one repair: left alone");
        Check(BathTwinCore.Kind(false, true, false, "Vomit") == BathTwinCore.kKindNone, "all-in-one vomit: left alone");
        Check(BathTwinCore.Kind(false, true, false, "PushWoohooInAllInOneBathroom") == BathTwinCore.kKindNone, "all-in-one woohoo: left alone");
        Check(BathTwinCore.Kind(false, false, true, "UpgradePowerCleanse") == BathTwinCore.kKindNone, "sonic shower upgrade: left alone");
        Check(BathTwinCore.Kind(false, false, false, "UseToilet") == BathTwinCore.kKindNone, "other objects: left alone");
        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
