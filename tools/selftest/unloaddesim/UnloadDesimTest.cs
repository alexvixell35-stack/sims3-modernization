using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline check of the Sim-blocked unload rules (mods/ts3fixes/src/UnloadDesimCore.cs, docs/370 §42).
static class UnloadDesimTest
{
    static int fails;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

    static CloudedCore.LotFacts NpcHome()
    {
        CloudedCore.LotFacts f = new CloudedCore.LotFacts();
        f.WorldLot = f.ActiveLot = f.HouseholdHome = f.HouseholdProperty = f.Houseboat = f.HouseholdNear = f.CameraNear = CloudedCore.kNo;
        f.ScriptRefers = f.FutureWorld = f.PurchasableVenue = f.UntaggedVenue = f.TombOrShell = CloudedCore.kNo;
        f.HouseholdKnown = CloudedCore.kYes;
        f.SimsOn = f.SimRefers = f.Residential = f.Occupied = CloudedCore.kYes;   // NPC residents at home (docs/370 §23)
        f.Objects = 40; f.ObjectsScanned = CloudedCore.kYes;
        return f;
    }

    static int Main()
    {
        // mark / live rules: the four NPC-home rules lift only with DesimClear = yes
        CloudedCore.LotFacts f = NpcHome();
        Eq(CloudedCore.kSimsOn, CloudedCore.Decide(f, true), "stub off: Sim on lot refuses");
        f.DesimClear = CloudedCore.kYes;
        Eq(CloudedCore.kCloudable, CloudedCore.Decide(f, true), "stub clear: NPC home cloudable");
        Eq(0, CloudedCore.AllReasons(f, true).Count, "AllReasons agrees");
        f.CameraNear = CloudedCore.kYes;
        Eq(CloudedCore.kCameraNear, CloudedCore.Decide(f, true), "other rules still hold");
        f = NpcHome(); f.DesimClear = CloudedCore.kYes; f.HouseholdHome = CloudedCore.kYes;
        Eq(CloudedCore.kHome, CloudedCore.Decide(f, true), "household home never lifted");
        f = NpcHome(); f.DesimClear = CloudedCore.kYes; f.ScriptRefers = CloudedCore.kYes;
        Eq(CloudedCore.kScriptRefers, CloudedCore.Decide(f, true), "role/situation not lifted");
        f = NpcHome(); f.DesimClear = CloudedCore.kUnknown;
        Eq(CloudedCore.kSimsOn, CloudedCore.Decide(f, true), "unknown clear = not lifted");

        // per-Sim: household / selected never touched, unknown scope = household
        Eq(UnloadDesimCore.kKeep, UnloadDesimCore.Classify(true, true, true, false, false, false, false), "household Sim on lot keeps the lot");
        Eq(UnloadDesimCore.kKeep, UnloadDesimCore.Classify(false, false, true, false, false, false, false), "unknown scope counts as household");
        Eq(UnloadDesimCore.kKeep, UnloadDesimCore.Classify(true, true, false, true, false, false, false), "household resident elsewhere keeps the lot");
        Eq(UnloadDesimCore.kDestroy, UnloadDesimCore.Classify(false, true, true, true, false, false, false), "unseen NPC on lot: destroy");
        Eq(UnloadDesimCore.kWalkOff, UnloadDesimCore.Classify(false, true, true, true, false, true, false), "seen NPC on lot: walk off (no wait)");
        Eq(UnloadDesimCore.kWalkOff, UnloadDesimCore.Classify(false, true, false, false, true, true, false), "seen NPC heading, before clouding: walk off");
        Eq(UnloadDesimCore.kPageIn, UnloadDesimCore.Classify(false, true, false, false, true, false, true), "heading to a clouded lot: page in");
        Eq(UnloadDesimCore.kIgnore, UnloadDesimCore.Classify(false, true, false, true, false, false, true), "NPC resident away: LotHome alone loads nothing");
        Eq(UnloadDesimCore.kIgnore, UnloadDesimCore.Classify(false, true, false, false, false, true, true), "unrelated Sim");

        List<int> a = new List<int>(new int[] { UnloadDesimCore.kDestroy, UnloadDesimCore.kWalkOff });
        Eq(true, UnloadDesimCore.LotClear(a), "walk-offs do not hold the lot");
        a.Add(UnloadDesimCore.kKeep);
        Eq(false, UnloadDesimCore.LotClear(a), "a kept Sim holds the lot");
        Eq(false, UnloadDesimCore.LotClear(new List<int>(new int[] { UnloadDesimCore.kPageIn })), "a page-in holds the lot");

        // cancel -> walk off -> de-instantiate, with the 2 s ceiling
        Eq(UnloadDesimCore.kWait, UnloadDesimCore.WalkStep(500, true, false, false, false), "seen, under ceiling: wait");
        Eq(UnloadDesimCore.kDoneDestroy, UnloadDesimCore.WalkStep(800, true, false, true, false), "unseen: destroy");
        Eq(UnloadDesimCore.kDoneFade, UnloadDesimCore.WalkStep(2000, true, false, false, false), "ceiling: EA fade");
        Eq(UnloadDesimCore.kDoneFade, UnloadDesimCore.WalkStep(10, true, false, false, true), "walk failed: EA fade");
        Eq(UnloadDesimCore.kDoneHousehold, UnloadDesimCore.WalkStep(3000, true, true, true, false), "became household: hands off");
        Eq(UnloadDesimCore.kDoneGone, UnloadDesimCore.WalkStep(100, false, false, false, false), "already gone");

        Console.WriteLine(fails == 0 ? "unloaddesim: all cases pass" : "unloaddesim: " + fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
