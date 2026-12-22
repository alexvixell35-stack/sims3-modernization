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
                int would = hh ? kHslWouldHh : kHslWould, done = hh ? kHslLentHh : kHslLent;
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + done + "=" + c[done] + ", errors " + kHslErrors + "=" + c[kHslErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "homespacelend <run|result|hhresult>";
            // HslCan(spaceOnOwnerLot, reservedForOther, spaceEmpty, reservedSameOwner, reservedAway, reservedBusy, sizeOk)
            bool rows = HslCan(true, true, true, true, true, false, true) && !HslCan(false, true, true, true, true, false, true)
                && !HslCan(true, false, true, true, true, false, true) && !HslCan(true, true, false, true, true, false, true)
                && !HslCan(true, true, true, false, true, false, true) && !HslCan(true, true, true, true, false, false, true)
                && !HslCan(true, true, true, true, true, true, true) && !HslCan(true, true, true, true, true, false, false);
            bool on = ShortcutOn("homespacelend"), hhOn = ShortcutOn("homespacelendhh");
            return "homespacelend check (homespacelend " + (on ? "on" : "off") + ", homespacelendhh " + (hhOn ? "on" : "off") + "): rows=" + rows + ", hooked=" + sHslHooked
                + "; verdict: " + (!rows ? "UNEXPECTED" : on && hhOn ? "FIXED" : "BROKEN") + "; lent " + c[kHslLent] + ", household lent " + c[kHslLentHh]
                + ", would " + c[kHslWould] + ", household would " + c[kHslWouldHh] + ", errors " + c[kHslErrors];
        }
    }
}
