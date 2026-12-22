namespace Ts3Fixes
{
    // coldspotnull / coldspotempty harness checks (docs/4301). Read-only.
    public static partial class Fixes
    {
        static bool CspRows()
        {
            return CspPlan(false, false, 3, 0, true, true) == 0 && CspPlan(true, false, 0, 0, true, true) == 0
                && CspPlan(true, false, 3, 0, true, true) == 1 && CspPlan(true, false, 3, 0, false, true) == 0
                && CspPlan(true, false, 3, 2, true, true) == 0 && CspPlan(true, true, 3, 2, true, true) == 2
                && CspPlan(true, true, 3, 2, true, false) == 0 && CspPlan(true, true, 3, 0, true, true) == 1;
        }

        // ColdSpotNullCheck run|result: result line "coldspotnull result (switch on|off): would 39411=, fixed 39410=, caught 39412=, errors 39415="
        public static object ColdSpotNullCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("coldspotnull");
            string counters = "would 39411=" + c[kCspNullWould] + ", fixed 39410=" + c[kCspNullFixed] + ", caught 39412=" + c[kCspCaught] + ", errors 39415=" + c[kCspErrors];
            if (what == "result") { string line = "coldspotnull result (switch " + (on ? "on" : "off") + "): " + counters; DiagLine(line); return line; }
            if (what != "run") return "coldspotnull <run|result>";
            bool rows = CspRows(), handle = sCspMap != null;
            return "coldspotnull check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", handle=" + handle + "; verdict: "
                + (!rows || !handle ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }

        // ColdSpotEmptyCheck run|result: result line "coldspotempty result (switch on|off): would 39414=, fixed 39413=, errors 39415="
        public static object ColdSpotEmptyCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("coldspotempty");
            string counters = "would 39414=" + c[kCspEmptyWould] + ", fixed 39413=" + c[kCspEmptyFixed] + ", errors 39415=" + c[kCspErrors];
            if (what == "result") { string line = "coldspotempty result (switch " + (on ? "on" : "off") + "): " + counters; DiagLine(line); return line; }
            if (what != "run") return "coldspotempty <run|result>";
            bool rows = CspRows(), handle = sCspMap != null;
            return "coldspotempty check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", handle=" + handle + "; verdict: "
                + (!rows || !handle ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
