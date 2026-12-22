namespace Ts3Fixes
{
    // venueambclosed / venueambskip harness check (docs/3000). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // VenueAmbienceCheck(sw, what), sw = venueambclosed | venueambskip:
        //   run     the rule rows, the members the hooks read (found or the missing name) and the counters
        //   result  one line "<sw> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log for logRequire)
        public static object VenueAmbienceCheck(string sw, string what)
        {
            int first = sw == "venueambclosed" ? kVacWould : sw == "venueambskip" ? kVasWould : -1;
            if (first < 0) return "VenueAmbienceCheck <venueambclosed|venueambskip> <run|result>";
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            string counters = "would " + first + "=" + c[first] + ", fixed " + (first + 1) + "=" + c[first + 1] + ", errors " + (first + 2) + "=" + c[first + 2];
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "VenueAmbienceCheck " + sw + " <run|result>";
            bool rows;
            if (sw == "venueambclosed")
                // shipped thresholds 3 / 6 / 8: a start from silence at 6 and 8 only, closed lot only, never while a loop plays,
                // and a tuned low == mid keeps EA's stop (low is tested first)
                rows = VaClosedStart(6, false, true, 3, 6, 8) && VaClosedStart(8, false, true, 3, 6, 8)
                    && !VaClosedStart(3, false, true, 3, 6, 8) && !VaClosedStart(5, false, true, 3, 6, 8)
                    && !VaClosedStart(6, true, true, 3, 6, 8) && !VaClosedStart(6, false, false, 3, 6, 8)
                    && !VaClosedStart(3, false, true, 3, 3, 8);
            else
                rows = VaSkipAdd(true, true, false, true) && !VaSkipAdd(true, true, true, true) && !VaSkipAdd(true, true, false, false)
                    && !VaSkipAdd(false, true, false, true) && !VaSkipAdd(true, false, false, true);
            string miss = VaMissing();
            string verdict = !rows || miss != null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", members " + (miss == null ? "found" : "missing " + miss)
                + "; verdict: " + verdict + "; " + counters;
        }
    }
}
