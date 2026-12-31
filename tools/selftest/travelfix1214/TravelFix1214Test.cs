using System;
using Ts3Fixes;

// Offline checks of TravelFix1214Core (mods/ts3fixes/src/TravelFix1214.cs, docs/2052). The mutant rows are EA's own
// behaviour: each one must give the broken result the fix is there to change.
static class TravelFix1214Test
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    const int kCap = 8;  // EA's household cap (Phone, PhilosopherStone, Pregnancy: 8 - NumActorMembersCountingPregnancy)

    // EA's NDaysSinceLastTripCheckFunction (DnP and challenge): kept only when a trip was recorded N days ago or more
    static bool TripNodeKept(int lastTrip, int today, int n) { return !(lastTrip == 0 || today - lastTrip < n); }

    static int Main()
    {
        // 1. earlydepcap: 7 in the world, 1 went home early
        int eaCount = 7 + 0;  // EA: the leaver is out of the household and not in mEarlyDepartureIds yet
        Check(eaCount < kCap, "mutant (EA): household of 8 with an early leaver may add a 9th");
        int fixCount = 7 + TravelFix1214Core.EarlyCount(false, false);
        Check(fixCount == kCap, "fix: the early leaver counts, the cap holds at 8");
        Check(TravelFix1214Core.EarlyCount(false, true) == 2, "a pregnant early leaver counts twice (EA's id rule)");
        Check(TravelFix1214Core.EarlyCount(true, false) == 0 && TravelFix1214Core.EarlyCount(true, true) == 0, "still in the household (last Sim, before the return): not counted twice");

        // 2. vachomerezone: one rezoned deed worth 30000, three trips
        Check(TravelFix1214Core.Rezoned(true, false), "lot there, no longer player-ownable: EA refunds it");
        Check(!TravelFix1214Core.Rezoned(true, true), "still a vacation lot: kept");
        Check(!TravelFix1214Core.Rezoned(false, false), "lot gone: EA does nothing, nor does the fix");
        int eaRefunds = 0, fixRefunds = 0;
        bool eaHeld = true, fixHeld = true;
        for (int trip = 0; trip < 3; trip++)
        {
            if (eaHeld && TravelFix1214Core.Rezoned(true, false)) eaRefunds += 30000;  // EA removes from a copy only
            if (fixHeld && TravelFix1214Core.Rezoned(true, false)) { fixRefunds += 30000; fixHeld = false; }
        }
        Check(eaRefunds == 90000 && eaHeld, "mutant (EA): refunded on every trip and still owned");
        Check(fixRefunds == 30000 && !fixHeld, "fix: refunded once, then gone");

        // 3. tripbillsmerge: 100 unpaid before the trip, 250 charged on the trip
        Check(TravelFix1214Core.MergedBills(false, 100, 350) == 100, "mutant (EA): the trip's 250 is lost");
        Check(TravelFix1214Core.MergedBills(true, 100, 350) == 350, "fix: home owes 350");
        Check(TravelFix1214Core.MergedBills(true, 100, 0) == 0, "bills paid on the trip are not owed again");

        // 4. midlifetripmerge: wish count and date only when the stream carried them
        Check(!TravelFix1214Core.McCopyWishes(0), "zero imported date (midlifewishsave off, or no crisis): home keeps its wishes");
        Check(TravelFix1214Core.McCopyWishes(123456789L), "imported date set: wishes and date copied");

        // 5. lasttriptime: return on day 40, node N = 7
        Check(!TripNodeKept(0, 47, 7) && !TripNodeKept(0, 400, 7), "mutant (EA): last trip stays 0, the node is thrown away forever");
        int last = TravelFix1214Core.LastTrip(true, true, 40, 0);
        Check(last == 40, "fix: a World Adventures return records the home day");
        Check(TripNodeKept(last, 47, 7) && !TripNodeKept(last, 45, 7), "fix: the node is kept from day 47 on, not before");
        Check(TravelFix1214Core.LastTrip(true, false, 40, 12) == 12, "University / Future return or a start-of-trip merge: unchanged");
        Check(TravelFix1214Core.LastTrip(false, true, 40, 12) == 12, "switch off: unchanged");

        // 6. tripcostreset: funds 1000, trip 600
        Check(!TravelFix1214Core.Paid(false, 500, 600) && TravelFix1214Core.Paid(false, 600, 600), "car: charged only with enough funds");
        Check(TravelFix1214Core.Paid(true, 0, 600), "University van: always charged");
        int funds = 1000 - 600;  // reset while routing
        Check(funds == 400, "mutant (EA): a reset before boarding keeps the 600");
        if (TravelFix1214Core.Refund(true, true, false, true)) funds += 600;
        Check(funds == 1000, "fix: refunded");
        Check(!TravelFix1214Core.Refund(true, true, true, true), "trigger ran (it travels or refunds itself): no second refund");
        Check(!TravelFix1214Core.Refund(true, true, false, false), "Run returned normally: no refund");
        Check(!TravelFix1214Core.Refund(true, false, false, true), "nothing charged: no refund");
        Check(!TravelFix1214Core.Refund(false, true, false, true), "switch off: EA");

        // 7. dyingtripend: a 3-day trip, someone dying on the night of day 4, the return on day 5
        int eaDays = 0, fixDays = 0;
        for (int day = 4; day <= 5; day++)
        {
            bool dying = day == 4;
            eaDays += TravelFix1214Core.DaysAdded(day);  // EA adds before it tests for dying
            if (!TravelFix1214Core.SkipTripOver(true, day, 3, false, dying)) fixDays += TravelFix1214Core.DaysAdded(day);
        }
        Check(eaDays == 7, "mutant (EA): 3 + 4 = 7 days counted for a 4-day stay");
        Check(fixDays == 4, "fix: 4 days, counted once on the night the return fires");
        Check(!TravelFix1214Core.SkipTripOver(true, 3, 3, false, true), "last day, not over yet: EA");
        Check(!TravelFix1214Core.SkipTripOver(true, 4, 3, true, true), "already travelling: EA");
        Check(!TravelFix1214Core.SkipTripOver(true, 4, 3, false, false), "nobody dying: EA returns");
        Check(!TravelFix1214Core.SkipTripOver(false, 4, 3, false, true), "switch off: EA");

        // 8. portalboarding
        Check(TravelFix1214Core.PortalRefuse(true, false), "actor fails the boarding check: refused");
        Check(!TravelFix1214Core.PortalRefuse(true, true), "actor boards: EA's travel");
        Check(!TravelFix1214Core.PortalRefuse(false, false), "mutant (EA) / switch off: the actor is never checked");

        Console.WriteLine("travelfix1214: " + (sRun - sFail) + "/" + sRun + " ok");
        return sFail == 0 ? 0 : 1;
    }
}
