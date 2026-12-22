namespace Ts3Fixes
{
    // highchairbowl / highchairbowlfirst harness check (docs/4103). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HighChairBowlCheck run: decision rows. result: one line "highchairbowl result (bowl on|off, first on|off): would bowl 38233=,
        //   would first 38234=, fixed null 38230=, fixed orphan 38231=, fixed first 38232=, errors 38235=" (to ts3native.log too)
        public static object HighChairBowlCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("highchairbowl"), first = ShortcutOn("highchairbowlfirst");
            string counters = "would bowl 38233=" + c[kHcbWould] + ", would first 38234=" + c[kHcbWouldFirst] + ", fixed null 38230=" + c[kHcbNull]
                + ", fixed orphan 38231=" + c[kHcbOrphan] + ", fixed first 38232=" + c[kHcbFirst] + ", errors 38235=" + c[kHcbErrors];
            string sw = "(bowl " + (on ? "on" : "off") + ", first " + (first ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "highchairbowl result " + sw + ": " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "highchairbowl <run|result>";
            bool rows = HcbFirstDecide(true, false) == 0 && HcbFirstDecide(true, true) == 1 && HcbFirstDecide(false, true) == 2
                && HcbOrphanDecide(true, true, true, false) == 1 && HcbOrphanDecide(false, true, true, false) == 2
                && HcbOrphanDecide(true, true, true, true) == 0 && HcbOrphanDecide(true, false, true, false) == 0 && HcbOrphanDecide(true, true, false, false) == 0;
            return "highchairbowl check " + sw + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on && first ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
