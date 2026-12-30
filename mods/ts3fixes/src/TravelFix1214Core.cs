namespace Ts3Fixes
{
    // Game-independent rules of the travel fixes (TravelFix1214.cs, docs/2052). Self-check: tools/selftest/travelfix1214.
    public static class TravelFix1214Core
    {
        // 1. earlydepcap: what one early leaver adds to "household members not in the world": EA's own rule for the ids it
        // keeps once the trip ends (1, and 1 more when pregnant); nothing while it is still in the household counted.
        // mutant: ["earlydepcap: early leaver not counted (EA)", "return member ? 0 : (pregnant ? 2 : 1);", "return 0;"]
        // mutant: ["earlydepcap: pregnancy not counted", "return member ? 0 : (pregnant ? 2 : 1);", "return member ? 0 : 1;"]
        // mutant: ["earlydepcap: a member still in the household counted twice", "return member ? 0 : (pregnant ? 2 : 1);", "return pregnant ? 2 : 1;"]
        public static int EarlyCount(bool member, bool pregnant) { return member ? 0 : (pregnant ? 2 : 1); }

        // 2. vachomerezone: EA's refund test in TravelUtil.ProcessDeedsAndMoveInHousehold (the lot is there and no longer
        // a player-ownable vacation lot). The fix drops exactly these deeds after EA's refund.
        // mutant: ["vachomerezone: a deed with no lot dropped", "return lotFound && !playerOwnable;", "return !playerOwnable;"]
        // mutant: ["vachomerezone: a vacation lot dropped", "return lotFound && !playerOwnable;", "return lotFound;"]
        public static bool Rezoned(bool lotFound, bool playerOwnable) { return lotFound && !playerOwnable; }

        // 3. tripbillsmerge: the home household's unpaid bills after Household.MergeTravelData. The travel copy started
        // from the home value (export / import carry it) and the home world does not run during the trip.
        // mutant: ["tripbillsmerge: the trip's bills lost (EA)", "return on ? travel : home;", "return home;"]
        // mutant: ["tripbillsmerge: acts with the switch off", "return on ? travel : home;", "return travel;"]
        public static int MergedBills(bool on, int home, int travel) { return on ? travel : home; }

        // 4. midlifetripmerge: the wish count and update date are copied only when the imported manager has a date. A
        // crisis start sets both (wishes 0, date now), so a zero date means the travel stream did not carry them
        // (midlifewishsave off at either end) or there never was a crisis; the home copy's values then stay.
        // mutant: ["midlifetripmerge: a zero date copied", "return importedDateTicks != 0;", "return true;"]
        public static bool McCopyWishes(long importedDateTicks) { return importedDateTicks != 0; }

        // 5. lasttriptime: VisaManager.mLastTimeOnVacation after a merge: the home day on a World Adventures return
        // (EA's University return does the same for LastTimeAtUniversity), else unchanged.
        // mutant: ["lasttriptime: acts with the switch off", "return on && vacationReturn ? today : stored;", "return vacationReturn ? today : stored;"]
        // mutant: ["lasttriptime: every merge records the day", "return on && vacationReturn ? today : stored;", "return on ? today : stored;"]
        public static int LastTrip(bool on, bool vacationReturn, int today, int stored) { return on && vacationReturn ? today : stored; }

        // 6. tripcostreset: did EA's Run take the cost? The car checks funds first; the University van always charges.
        // mutant: ["tripcostreset: exact funds not charged", "return alwaysCharged || funds >= cost;", "return alwaysCharged || funds > cost;"]
        // mutant: ["tripcostreset: the van charges only with funds", "return alwaysCharged || funds >= cost;", "return funds >= cost;"]
        public static bool Paid(bool alwaysCharged, int funds, int cost) { return alwaysCharged || funds >= cost; }

        // Refund when the cost was taken, the trigger (which travels or refunds itself) never ran and Run ended by an
        // exception (a reset while routing).
        // mutant: ["tripcostreset: refund with the switch off", "return on && paid && threw && !triggered;", "return paid && threw && !triggered;"]
        // mutant: ["tripcostreset: refund of nothing charged", "return on && paid && threw && !triggered;", "return on && threw && !triggered;"]
        // mutant: ["tripcostreset: refund after a normal Run", "return on && paid && threw && !triggered;", "return on && paid && !triggered;"]
        // mutant: ["tripcostreset: second refund after the trigger", "return on && paid && threw && !triggered;", "return on && paid && threw;"]
        public static bool Refund(bool on, bool paid, bool triggered, bool threw) { return on && paid && threw && !triggered; }

        // 7. dyingtripend: EA's trip-over night with a dying household member: days are added and the dialog shows,
        // but the return is refused until a later night. The fix leaves that night to EA's next midnight call.
        // mutant: ["dyingtripend: skips the last day itself", "day > length && !travelling", "day >= length && !travelling"]
        // mutant: ["dyingtripend: skips while travelling", "&& !travelling && anyDying;", "&& anyDying;"]
        // mutant: ["dyingtripend: skips with nobody dying", "&& !travelling && anyDying;", "&& !travelling;"]
        // mutant: ["dyingtripend: skips with the switch off", "return on && day > length", "return day > length"]
        public static bool SkipTripOver(bool on, int day, int length, bool travelling, bool anyDying) { return on && day > length && !travelling && anyDying; }

        // Days EA adds to each traveller per trip-over night (UpdateDaysSpentInWorld(.., CurrentDayOfTrip - 1)).
        // mutant: ["dyingtripend: one day too many per night", "return day - 1;", "return day;"]
        public static int DaysAdded(int day) { return day - 1; }

        // 8. portalboarding: refuse the time portal trip when the actor fails EA's own final boarding check.
        // mutant: ["portalboarding: refuses with the switch off", "return on && !actorBoards;", "return !actorBoards;"]
        // mutant: ["portalboarding: refuses an actor who boards", "return on && !actorBoards;", "return on;"]
        public static bool PortalRefuse(bool on, bool actorBoards) { return on && !actorBoards; }
    }
}
