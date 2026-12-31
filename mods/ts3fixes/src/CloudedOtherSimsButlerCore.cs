// Package BU (docs/handoff/clouded-butler-1228.md): when a butler may leave a far lot, and how EA's own request brings him back. Pure.
namespace Ts3Fixes
{
    public static class ButlerCore
    {
        public const int kNone = 0, kWait = 1, kDrop = 2, kRepair = 3, kPass = 4, kPair = 5;

        // null = may leave. Asked again right before the exit
        public static string LeaveHold(bool household, bool familyOnLot, bool seen, bool slot, bool arrived, bool rowWritten)
        {
            if (household) return "household";
            if (familyOnLot) return "family on the lot";
            if (seen) return "seen";
            if (slot) return "slot";
            if (!arrived) return "not arrived yet";   // no pay date to keep
            if (!rowWritten) return "row not written";
            return null;
        }

        // After Exit(), never before: EA's MakeServiceRequest does nothing while a butler is assigned. A request that is still open
        // (recurrent, NRaas Overwatch) is left alone
        public static bool AddRequest(bool requestOpen, bool assigned) { return !requestOpen && !assigned; }

        // the NeedsAssignment prefix: false = answer "no" for EA, true = EA's own test
        public static bool AssignAllowed(bool hasRow, bool loaded, bool leaving) { return !leaving && (!hasRow || loaded); }

        // one step for a lot with a row. The pay date is set by EA at the arrival, so the pairing waits for it
        public static int Return(bool hasRow, bool sameFamily, bool loaded, bool situation, bool arrived, bool requestOpen)
        {
            if (!hasRow) return kNone;
            if (!sameFamily) return kDrop;
            if (!loaded) return kWait;
            if (situation) return arrived ? kPair : kWait;
            return requestOpen ? kPass : kRepair;
        }

        // days worked and not paid yet; the days he is away are not counted
        public static int OwedDays(int today, int lastPaid) { return today > lastPaid ? today - lastPaid : 0; }
        // EA pays (today - last paid) days, so the date moves back by the days still owed
        public static int PaidDate(int today, int owedDays) { return owedDays > 0 ? today - owedDays : today; }
        // never later than EA's date: a butler who never left (failed exit, quit without a save) keeps the older one
        public static int NewPaidDate(int eaDate, int today, int owedDays) { return System.Math.Min(eaDate, PaidDate(today, owedDays)); }
    }
}
