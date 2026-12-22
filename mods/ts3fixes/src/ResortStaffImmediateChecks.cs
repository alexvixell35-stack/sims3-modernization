namespace Ts3Fixes
{
    // resortstaffimmediate harness check (docs/2803). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ResortStaffImmediateCheck run: the rule rows (only a waiting exit of an Immediate worker with the switch on skips
        //   EA's wait) and whether the ExitTower definition field was found at load.
        //   result  one line "resortstaffimmediate result (switch on|off): would 30130=, fixed 30131=, errors 30132=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object ResortStaffImmediateCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("resortstaffimmediate");
            string counters = "would 30130=" + c[kRsiWould] + ", fixed 30131=" + c[kRsiFixed] + ", errors 30132=" + c[kRsiErrors];
            if (what == "result")
            {
                string line = "resortstaffimmediate result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "resortstaffimmediate <run|result>";
            bool rows = RsiSkip(true, true, true) && !RsiSkip(true, true, false) && !RsiSkip(false, true, true) && !RsiSkip(true, false, true);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "resortstaffimmediate check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; ExitTower field found=" + (sRsiSkipField != null)
                + "; verdict: " + verdict + "; " + counters;
        }
    }
}
