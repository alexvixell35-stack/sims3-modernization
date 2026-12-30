// Offline checks of clouded lever 2 unit rules (mods/ts3fixes/src/CloudedHouseboatsCore.cs, docs/370 §44).
using System;
using Ts3Fixes;

static class CloudedHouseboatsTest
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) { fails++; Console.WriteLine("FAIL " + what); } }

    static int Main()
    {
        // unit bits round trip, range, native "no row"
        // docs/370 §55: the unit is ext bits 0-3 beside lever 3c (bits 4-31)
        Check(CloudedHouseboatsCore.UnitOf(CloudedHouseboatsCore.UnitBits(7) | 0x30u | 0xABCD00u) == 7, "unit 7 round trip beside the lever 3c bits");
        Check(CloudedHouseboatsCore.UnitBits(0) == 0 && CloudedHouseboatsCore.UnitBits(16) == 0, "unit 0 / 16 give no bits");
        Check(CloudedHouseboatsCore.UnitBits(15) == 0xFu && CloudedHouseboatsCore.UnitBits(12) == 12u, "unit 15 fills the mask; Isla Paradiso's 12 fit");
        Check(CloudedHouseboatsCore.UnitOf(~0u) == 0, "no row (~0) is no unit");
        Check(CloudedHouseboatsCore.UnitOf(0x30u | 0xFFFF00u) == 0, "lever 3c ext bits alone are no unit");

        // candidates: household first, whatever else holds
        Func<bool, bool, bool, bool, bool, bool, bool, bool, int, int> C = CloudedHouseboatsCore.Candidate;
        Func<bool, bool, bool, bool, bool, bool, bool, bool, int, bool, int> C2 = CloudedHouseboatsCore.Candidate;
        Check(C(false, true, true, false, true, true, true, false, 0) == CloudedHouseboatsCore.kCandidate, "docked NPC-free hull on its dock: candidate");
        Check(C(false, true, false, false, false, false, false, false, 0) == CloudedHouseboatsCore.kCandidate, "empty dock: candidate");
        Check(C(true, true, false, false, false, false, false, false, 0) == CloudedHouseboatsCore.kHouseholdSails, "household on a houseboat: no port clouds");
        Check(C(false, true, true, true, true, true, true, false, 0) == CloudedHouseboatsCore.kHouseholdBoat, "household (or unknown) houseboat never");
        Check(C(true, true, true, true, true, true, true, false, 0) == CloudedHouseboatsCore.kHouseholdSails, "household rule before the rest");
        Check(C(false, false, false, false, false, false, false, false, 0) == CloudedHouseboatsCore.kNoGangway, "port without gangway");
        Check(C(false, true, true, false, false, true, true, false, 0) == CloudedHouseboatsCore.kHullNotDocked, "hull at sea or sailing");
        Check(C(false, true, true, false, true, false, true, false, 0) == CloudedHouseboatsCore.kHullOffDock, "hull not on the dock lot");
        Check(C(false, true, true, false, true, true, false, false, 0) == CloudedHouseboatsCore.kHullNoLot, "hull not bound to its lot");
        Check(C(false, true, true, false, true, true, true, true, 0) == CloudedHouseboatsCore.kHullBusy, "hull in use or driven");
        Check(C(false, true, false, false, false, false, false, false, 15) == CloudedHouseboatsCore.kUnitsFull && C(false, true, false, false, false, false, false, false, 14) == CloudedHouseboatsCore.kCandidate, "unit numbers full past 15 (the 16th port stays loaded)");

        // whole units only
        Check(CloudedHouseboatsCore.Whole(2, 2) && CloudedHouseboatsCore.Whole(1, 1), "whole unit marks");
        Check(CloudedHouseboatsCore.RowsFit(510, 2) && !CloudedHouseboatsCore.RowsFit(511, 2) && !CloudedHouseboatsCore.RowsFit(512, 1), "a unit is marked only with room for every member");
        Check(!CloudedHouseboatsCore.Whole(2, 1) && !CloudedHouseboatsCore.Whole(2, 0) && !CloudedHouseboatsCore.Whole(0, 0), "part unit never");

        // split after load
        Check(CloudedHouseboatsCore.Split(2, 1), "one of two born: split");
        Check(!CloudedHouseboatsCore.Split(2, 2) && !CloudedHouseboatsCore.Split(2, 0) && !CloudedHouseboatsCore.Split(1, 1), "whole or none: no split");

        // page order: ports first, then the rest, stable
        int[] o = CloudedHouseboatsCore.PageOrder(new bool[] { false, true, false, true });
        Check(o.Length == 4 && o[0] == 1 && o[1] == 3 && o[2] == 0 && o[3] == 2, "port lots first");

        // unit re-cloud (docs/370 §78.2): free unit numbers, which member the op lifts, when a lone houseboat lot pages back in
        Check(CloudedHouseboatsCore.FreeUnit(new int[0]) == 1 && CloudedHouseboatsCore.FreeUnit(new int[] { 1, 2, 4 }) == 3, "lowest free unit");
        Check(CloudedHouseboatsCore.FreeUnit(new int[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 }) == 0, "15 units held: full");
        Check(CloudedHouseboatsCore.FreeUnit(new int[] { 2, 2, 1 }) == 3, "duplicates (two rows of one unit) count once");
        Check(CloudedHouseboatsCore.UnitLift(7, 7, 9, false), "the op's houseboat lot is lifted");
        Check(!CloudedHouseboatsCore.UnitLift(9, 7, 9, false) && CloudedHouseboatsCore.UnitLift(9, 7, 9, true), "the port lot only once the houseboat lot is out");
        Check(!CloudedHouseboatsCore.UnitLift(5, 7, 9, true) && !CloudedHouseboatsCore.UnitLift(0, 0, 0, true), "no op or another lot: refused");
        Check(CloudedHouseboatsCore.UnitUndo(false, 0), "a final port refusal pages the houseboat lot back in");
        // B5: half a unit out comes back; only a harness op waits with it
        Check(CloudedHouseboatsCore.UnitKeepsHalf(true, false, 0) && !CloudedHouseboatsCore.UnitKeepsHalf(true, true, 0), "a harness retry waits, the trigger does not");
        string busy = "native begin -7 (lot untouched) (page-in busy) (retry)";   // CloudedReentryCore.kPageInBusy
        Check(!CloudedHouseboatsCore.UnitKeepsHalf(busy.Contains(" in flight"), false, 0) && CloudedHouseboatsCore.UndoneAnswer(busy).EndsWith("(undone)"), "port refused for a page-in: houseboat lot back at once");
        Check(!CloudedHouseboatsCore.UnitKeepsHalf(false, false, 0) && !CloudedHouseboatsCore.UnitKeepsHalf(true, false, CloudedHouseboatsCore.kUnitRetryUs), "final answer or wait over: nothing held");
        Check(!CloudedHouseboatsCore.UnitUndo(true, 1000000L) && CloudedHouseboatsCore.UnitUndo(true, CloudedHouseboatsCore.kUnitRetryUs), "a retry keeps it out until the retry ceiling");

        Check(CloudedHouseboatsCore.UndoneAnswer("x: desim in flight (retry)") == "x: desim (undone)", "paged back in: nothing retries it");

        // docs/394 I-749-12: pair from the live hull's own port; back-reference only when no live hull claims the gangway
        Check(CloudedHouseboatsCore.PairHull(1, true, true) == CloudedHouseboatsCore.kPairLive, "moved boat: its own port wins over a stale back-ref");
        Check(CloudedHouseboatsCore.PairHull(1, false, false) == CloudedHouseboatsCore.kPairLive, "live claim with no back-ref");
        Check(CloudedHouseboatsCore.PairHull(2, true, false) == CloudedHouseboatsCore.kPairConflict, "two hulls claim one gangway: conflict");
        Check(CloudedHouseboatsCore.PairHull(0, true, true) == CloudedHouseboatsCore.kPairNone, "back-ref hull docked elsewhere: old dock is empty");
        Check(CloudedHouseboatsCore.PairHull(0, true, false) == CloudedHouseboatsCore.kPairBackRef, "no claim, back-ref names no other port: fallback");
        Check(CloudedHouseboatsCore.PairHull(0, false, false) == CloudedHouseboatsCore.kPairNone, "no live hull: empty dock");
        Check(C2(false, true, true, false, true, true, true, false, 0, true) == CloudedHouseboatsCore.kTwoHulls, "conflict stays loaded");
        Check(C2(false, true, true, true, true, true, true, false, 0, true) == CloudedHouseboatsCore.kHouseholdBoat, "household claimer before conflict");
        Check(C2(true, true, true, false, true, true, true, false, 0, true) == CloudedHouseboatsCore.kHouseholdSails, "household sails before conflict");
        Check(C2(false, true, true, false, true, true, true, false, 0, false) == CloudedHouseboatsCore.kCandidate, "no conflict: candidate");

        // docs/370 §174: household port lot and departure gate (12-arg Candidate; the 10-arg one passes false, false)
        Func<bool, bool, int> C3 = (port, depart) => CloudedHouseboatsCore.Candidate(false, true, true, false, true, true, true, false, 0, false, port, depart);
        Check(C3(false, false) == CloudedHouseboatsCore.kCandidate, "no household port, no departure: candidate");
        Check(C3(true, false) == CloudedHouseboatsCore.kPortHousehold, "household (or unknown) port lot never");
        Check(C3(false, true) == CloudedHouseboatsCore.kDepartSoon, "departure due: stays loaded");
        Check(CloudedHouseboatsCore.Candidate(false, true, false, false, false, false, false, false, 0, false, false, true) == CloudedHouseboatsCore.kCandidate, "empty dock: no hull, no departure");
        Check(CloudedHouseboatsCore.Candidate(false, true, true, true, true, true, true, false, 0, false, true, true) == CloudedHouseboatsCore.kHouseholdBoat, "household boat before port and departure");
        Check(CloudedHouseboatsCore.Candidate(false, true, true, false, true, true, true, false, 0, true, true, false) == CloudedHouseboatsCore.kPortHousehold, "household port before the conflict");
        Check(CloudedHouseboatsCore.Candidate(false, true, true, false, true, true, true, true, 0, false, false, true) == CloudedHouseboatsCore.kHullBusy, "busy before departure");
        Check(CloudedHouseboatsCore.Candidate(false, true, true, false, true, true, true, false, 15, false, false, true) == CloudedHouseboatsCore.kDepartSoon, "departure before units full");
        Check(CloudedHouseboatsCore.Candidate(false, true, true, false, false, true, true, false, 0, false, false, true) == CloudedHouseboatsCore.kHullNotDocked, "sailing reads as not docked first");
        Check(CloudedHouseboatsCore.Why(99) == "why 99" && CloudedHouseboatsCore.Why(CloudedHouseboatsCore.kPortHousehold) == "household port lot" && CloudedHouseboatsCore.Why(CloudedHouseboatsCore.kDepartSoon).StartsWith("departure"), "why texts");
        // DepartSoon(helmQueued, alarmKnown, alarmArmed, minutes, npcHousehold)
        double L = CloudedHouseboatsCore.kDepartLeadMinutes;
        Check(CloudedHouseboatsCore.DepartSoon(false, true, true, L, true), "alarm due at the lead: departing");
        Check(!CloudedHouseboatsCore.DepartSoon(false, true, true, L + 1, true), "alarm past the lead: not departing");
        Check(CloudedHouseboatsCore.DepartSoon(false, true, true, 0, true), "alarm due now (or not found): departing");
        Check(!CloudedHouseboatsCore.DepartSoon(false, true, false, 0, true), "no alarm armed: not departing");
        Check(!CloudedHouseboatsCore.DepartSoon(false, true, true, 10, false), "vacant boat: EA never moves it");
        Check(CloudedHouseboatsCore.DepartSoon(true, true, false, 0, false), "helm interaction queued: departing");
        Check(CloudedHouseboatsCore.DepartSoon(false, false, false, 9999, false), "unreadable alarm: departing");
        Check(L == 150, "lead = one page-in lead (CloudedCore.kRoleLeadMinutes)");

        // live feed: every condition alone refuses; near either lot refuses; departure page-in at the lead
        Check(CloudedHouseboatsCore.FeedDue(true, true, true, false, false), "feed due");
        Check(!CloudedHouseboatsCore.FeedDue(false, true, true, false, false), "unknown household never feeds");
        Check(!CloudedHouseboatsCore.FeedDue(true, false, true, false, false) && !CloudedHouseboatsCore.FeedDue(true, true, false, false, false), "no home / not live");
        Check(!CloudedHouseboatsCore.FeedDue(true, true, true, true, false) && !CloudedHouseboatsCore.FeedDue(true, true, true, false, true), "job or second pass busy");
        Check(CloudedHouseboatsCore.FeedLot(false, false) && !CloudedHouseboatsCore.FeedLot(true, false) && !CloudedHouseboatsCore.FeedLot(false, true), "camera near dock or deck");
        Check(CloudedHouseboatsCore.DepartPageIn(1000, 850) && !CloudedHouseboatsCore.DepartPageIn(1000, 849) && CloudedHouseboatsCore.DepartPageIn(1000, 1100), "pages in one lead before the alarm");

        // early page-in keeps the original sail time
        Check(CloudedHouseboatsCore.RearmMinutes(1000, 850) == 150f, "re-arm with the minutes left");
        Check(CloudedHouseboatsCore.RearmMinutes(1000, 1000) == 0f && CloudedHouseboatsCore.RearmMinutes(1000, 1200) == 0f, "due passed: leave the fresh roll");
        Check(CloudedHouseboatsCore.RearmMinutes(1000, 999.5) == 0f && CloudedHouseboatsCore.RearmMinutes(1000, 998.5) > 0f, "under 1 minute left: leave it");

        // GetProxyPreInit fallback: a dock whose objects (and the objects its containers hold) are bound but not through PostLoad
        var live = new System.Collections.Generic.Dictionary<int, string>();   // GetProxy: empty before PostLoad
        var pre = new System.Collections.Generic.Dictionary<int, string> { { 1, "deck" }, { 2, "gangway" }, { 3, "chest" }, { 4, "inChest" } };
        int[] tokens = { 1, 2, 3, 4 }; int lost = 0;   // 4 is held by 3 (a container)
        foreach (int t in tokens) { string a1, b1; live.TryGetValue(t, out a1); pre.TryGetValue(t, out b1); if (CloudedHouseboatsCore.Fallback(a1, b1) == null) lost++; }
        Check(lost == 0, "no dock reference lost, containers included");
        live[2] = "gangwayLive";
        Check(CloudedHouseboatsCore.Fallback(live[2], pre[2]) == "gangwayLive", "a live proxy wins over pre-init");
        Check(CloudedHouseboatsCore.Fallback<string>(null, null) == null, "neither: unresolved stays null (counted, fails the page-in check)");

        // docs/370 §217.7 EmptyPort(gangwayKept, hull, twoHulls, boatUnderway, householdSails, portHousehold): each input alone refuses
        Check(CloudedHouseboatsCore.EmptyPort(true, false, false, false, false, false), "empty port, gangway kept: re-clouds");
        Check(!CloudedHouseboatsCore.EmptyPort(false, false, false, false, false, false), "gangway not kept: refused");
        for (int i = 0; i < 5; i++)
            Check(!CloudedHouseboatsCore.EmptyPort(true, i == 0, i == 1, i == 2, i == 3, i == 4), "empty port input " + i + " refuses");
        // docs/370 §217.7 r2 PortHeading(queueUnreadable, destUnknown, destIsThisPort, movingUnbound): a boat elsewhere does not block
        Check(!CloudedHouseboatsCore.PortHeading(false, false, false, false), "no boat heading here: port may re-cloud");
        for (int i = 0; i < 4; i++)
            Check(CloudedHouseboatsCore.PortHeading(i == 0, i == 1, i == 2, i == 3), "heading input " + i + " blocks");
        Console.WriteLine(fails == 0 ? "cloudedhouseboats ok" : fails + " FAIL");
        return fails == 0 ? 0 : 1;
    }
}
