namespace Ts3Fixes
{
    // homespacelend / homespacelendhh harness check (docs/2665). Read-only.
    public static partial class Fixes
    {
        // HomeSpaceLendCheck run       the rule table
        //                    result    homespacelend counters; also written to ts3native.log
        //                    hhresult  homespacelendhh counters; also written to ts3native.log
        public static object HomeSpaceLendCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result" || what == "hhresult")
            {
                bool hh = what == "hhresult";
                string sw = hh ? "homespacelendhh" : "homespacelend";
                int would = hh ? kHslqWouldHh : kHslqWould, done = hh ? kHslqLentHh : kHslqLent;
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + done + "=" + c[done] + ", errors " + kHslqErrors + "=" + c[kHslqErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "homespacelend <run|result|hhresult>";
            // HslqCan(spaceOnOwnerLot, reservedForOther, spaceEmpty, reservedSameOwner, reservedAway, reservedBusy, sizeOk)
            bool rows = HslqCan(true, true, true, true, true, false, true) && !HslqCan(false, true, true, true, true, false, true)
                && !HslqCan(true, false, true, true, true, false, true) && !HslqCan(true, true, false, true, true, false, true)
                && !HslqCan(true, true, true, false, true, false, true) && !HslqCan(true, true, true, true, false, false, true)
                && !HslqCan(true, true, true, true, true, true, true) && !HslqCan(true, true, true, true, true, false, false);
            bool on = ShortcutOn("homespacelend"), hhOn = ShortcutOn("homespacelendhh");
            return "homespacelend check (homespacelend " + (on ? "on" : "off") + ", homespacelendhh " + (hhOn ? "on" : "off") + "): rows=" + rows + ", hooked=" + sHslqHooked
                + "; verdict: " + (!rows ? "UNEXPECTED" : on && hhOn ? "FIXED" : "BROKEN") + "; lent " + c[kHslqLent] + ", household lent " + c[kHslqLentHh]
                + ", would " + c[kHslqWould] + ", household would " + c[kHslqWouldHh] + ", errors " + c[kHslqErrors];
        }
    }
}
