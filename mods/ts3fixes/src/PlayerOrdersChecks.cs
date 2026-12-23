namespace Ts3Fixes
{
    // Harness counters of PlayerOrders.cs (docs/12238). Read-only. result: one line "<name> result (switch on|off): would N=, fixed N=,
    // errors N=" (also to ts3native.log for the queue's logRequire).
    public static partial class Fixes
    {
        public static object ShuffleorderCheck(string what) { return PordResult("shuffleorder", what, kPordShuffle); }
        public static object SlotretryendCheck(string what) { return PordResult("slotretryend", what, kPordSeat); }
        public static object VisitfamilyCheck(string what) { return PordResult("visitfamily", what, kPordVisit); }
        public static object TrashorderCheck(string what) { return PordResult("trashorder", what, kPordTrash); }
        public static object ToiletorderCheck(string what) { return PordResult("toiletorder", what, kPordToilet); }
        public static object FacilityhhwaitCheck(string what) { return PordResult("facilityhhwait", what, kPordWait); }

        static object PordResult(string sw, string what, int would)
        {
            if (what != "result") return sw + " <result>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                + ", errors " + (would + 2) + "=" + c[would + 2];
            DiagLine(line);
            return line;
        }
    }
}
