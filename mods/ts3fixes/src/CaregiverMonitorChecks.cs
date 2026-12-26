namespace Ts3Fixes
{
    // caregivermonitorlazy harness check (docs/4104). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CaregiverMonitorCheck run: decision rows. result: one line "caregivermonitor result (lazy on|off): would 38241=,
        //   skipped 38240=, errors 38242=" (to ts3native.log too)
        public static object CaregiverMonitorCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("caregivermonitorlazy");
            string counters = "would 38241=" + c[kCgmWould] + ", skipped 38240=" + c[kCgmSkip] + ", errors 38242=" + c[kCgmErrors];
            string sw = "(lazy " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "caregivermonitor result " + sw + ": " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "caregivermonitor <run|result>";
            bool rows = CgmDecide(true, false, true, true) == 1 && CgmDecide(false, false, true, true) == 2 && CgmDecide(true, true, true, true) == 0
                && CgmDecide(true, false, false, false) == 0 && CgmDecide(true, false, true, false) == 0;
            return "caregivermonitor check " + sw + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
