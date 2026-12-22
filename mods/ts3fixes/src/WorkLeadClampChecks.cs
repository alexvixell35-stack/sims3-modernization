namespace Ts3Fixes
{
    // workleadclamp harness check (docs/2815). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // WorkLeadClampCheck run: the rule rows (a lead inside the 2 h window is kept; 3 h is capped at 1 h 55 min with the switch on
        //   and kept with it off; a 0 h window is left alone).
        //   result  one line "workleadclamp result (switch on|off): would 30250=, fixed 30251=, errors 30252=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object WorkLeadClampCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("workleadclamp");
            string counters = "would 30250=" + c[kWlcWould] + ", fixed 30251=" + c[kWlcFixed] + ", errors 30252=" + c[kWlcErrors];
            if (what == "result")
            {
                string line = "workleadclamp result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "workleadclamp <run|result>";
            float cap = 2f - kWlcMarginH;
            bool rows = WlcLead(1f, 2f, true) == 1f && WlcLead(3f, 2f, false) == 3f && WlcLead(3f, 2f, true) == cap
                && WlcLead(cap, 2f, true) == cap && WlcLead(3f, 0f, true) == 3f && WlcLead(2f, 2f, true) == cap;
            return "workleadclamp check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
