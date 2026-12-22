namespace Ts3Fixes
{
    // resortbubbleprice harness check (docs/2802). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ResortBubblePriceCheck run: the rule rows (skip only inside the bubble callback of the same manager, switch on).
        //   result  one line "resortbubbleprice result (switch on|off): saved 30120=, would 30121=, errors 30122=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object ResortBubblePriceCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("resortbubbleprice");
            string counters = "saved 30120=" + c[kRbpSaved] + ", would 30121=" + c[kRbpWould] + ", errors 30122=" + c[kRbpErrors];
            if (what == "result")
            {
                string line = "resortbubbleprice result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "resortbubbleprice <run|result>";
            bool rows = RbpSkip(true, true) && !RbpSkip(true, false) && !RbpSkip(false, true) && !RbpSkip(false, false);
            return "resortbubbleprice check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; callback open " + (sRbpMgr != null) + "; verdict: "
                + (!rows || sRbpMgr != null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
