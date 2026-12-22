namespace Ts3Fixes
{
    // vhomebedtime harness check (docs/4302). Read-only.
    public static partial class Fixes
    {
        // VhomeBedtimeCheck run|result: result line "vhomebedtime result (switch on|off): would 39421=, fixed 39420=, errors 39422="
        public static object VhomeBedtimeCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("vhomebedtime");
            string counters = "would 39421=" + c[kVhbWould] + ", fixed 39420=" + c[kVhbFixed] + ", errors 39422=" + c[kVhbErrors];
            if (what == "result") { string line = "vhomebedtime result (switch " + (on ? "on" : "off") + "): " + counters; DiagLine(line); return line; }
            if (what != "run") return "vhomebedtime <run|result>";
            bool rows = VhbApplies(true, false, false, false, false) && !VhbApplies(true, true, false, false, false) && !VhbApplies(false, false, false, false, false)
                && !VhbApplies(true, false, true, true, false) && VhbApplies(true, false, false, true, false) && !VhbApplies(true, false, false, false, true)
                && VhbNightVenue(true, true, 16f, 3f) && !VhbNightVenue(false, true, 16f, 3f) && !VhbNightVenue(true, true, 8f, 24f) && !VhbNightVenue(true, false, 0f, 0f)
                && VhbNightSim(true, false) && !VhbNightSim(true, true) && !VhbNightSim(false, false);
            return "vhomebedtime check (switch " + (on ? "on" : "off") + ", push " + VhbPush() + "): rows=" + rows + "; verdict: "
                + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
