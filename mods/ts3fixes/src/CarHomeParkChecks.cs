namespace Ts3Fixes
{
    // carhomepark / carhomeparkhh harness check (docs/2663). Read-only.
    public static partial class Fixes
    {
        // CarHomeParkCheck run       the rule tables
        //                  result    carhomepark counters; also written to ts3native.log
        //                  hhresult  carhomeparkhh counters; also written to ts3native.log
        public static object CarHomeParkCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result" || what == "hhresult")
            {
                bool hh = what == "hhresult";
                string sw = hh ? "carhomeparkhh" : "carhomepark";
                int would = hh ? kChpWouldHh : kChpWould, done = hh ? kChpParkedHh : kChpParked;
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + done + "=" + c[done]
                    + ", errors " + kChpErrors + "=" + c[kChpErrors] + ", back " + kChpBack + "=" + c[kChpBack] + ", left alone " + kChpLeft + "=" + c[kChpLeft];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "carhomepark <run|result|hhresult>";
            // ChpAction(carOrBike, ownedByHome, generated, flagged, carriedFromHome, placeFree)
            bool rows = ChpAction(true, true, false, false, false, true) == 2 && ChpAction(true, true, false, false, true, true) == 1
                && ChpAction(false, true, false, false, false, true) == 0 && ChpAction(true, false, false, false, false, true) == 0
                && ChpAction(true, true, true, false, false, true) == 0 && ChpAction(true, true, false, true, false, true) == 0
                && ChpAction(true, true, false, false, false, false) == 0
                // ChpEvent(hasHome, oldIsHome, newIsHome, oldIsNull)
                && ChpEvent(true, false, true, false) == 1 && ChpEvent(true, false, true, true) == 0 && ChpEvent(true, true, false, false) == 2
                && ChpEvent(true, true, true, false) == 0 && ChpEvent(true, false, false, false) == 0 && ChpEvent(false, false, false, false) == 0;
            bool on = ShortcutOn("carhomepark"), hhOn = ShortcutOn("carhomeparkhh");
            return "carhomepark check (carhomepark " + (on ? "on" : "off") + ", carhomeparkhh " + (hhOn ? "on" : "off") + "): rows=" + rows + ", listening=" + (sChpListener != null)
                + "; verdict: " + (!rows ? "UNEXPECTED" : on && hhOn ? "FIXED" : "BROKEN") + "; parked " + c[kChpParked] + ", household parked " + c[kChpParkedHh]
                + ", would " + c[kChpWould] + ", household would " + c[kChpWouldHh] + ", errors " + c[kChpErrors];
        }
    }
}
