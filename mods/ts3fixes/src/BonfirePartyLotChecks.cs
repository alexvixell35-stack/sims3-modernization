namespace Ts3Fixes
{
    // bonfirepartylot harness check (docs/5402). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BonfirePartyLotCheck run: the decision rows and the reflection handles.
        // result  one line "bonfirepartylot result (switch on|off): would 46020=, fixed 46021=, sent 46023=, no home 46024=, errors 46022="
        //         (also to ts3native.log for the queue's logRequire)
        public static object BonfirePartyLotCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("bonfirepartylot");
            string counters = "would 46020=" + c[kBflWould] + ", fixed 46021=" + c[kBflFixed] + ", sent 46023=" + c[kBflSent]
                + ", no home 46024=" + c[kBflNoHome] + ", errors 46022=" + c[kBflErrors];
            if (what == "result")
            {
                string line = "bonfirepartylot result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "bonfirepartylot <run|result>";
            bool rows = BflAway(false, false, true) && BflAway(true, false, true) && !BflAway(true, true, true) && !BflAway(true, false, false);
            bool members = sBflLeaveAlarm != null && sBflLeaveHours != null && sBflLeaveMethod != null;
            string verdict = !rows || !members ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "bonfirepartylot check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", members=" + members + "; verdict: " + verdict + "; " + counters;
        }
    }
}
