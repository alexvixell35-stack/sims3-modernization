using System.Collections.Generic;

namespace Ts3Fixes
{
    // alchemyreserve harness check (docs/3700). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // AlchemyReserveCheck run: pure rows (fill order: named lines before "Any" lines, empty lines left out; counter verdicts)
        //   and whether the three hook targets were found.
        //   result  one line "alchemyreserve result (switch on|off): would 35800=, fixed 35801=, refused 35802=, in use 35803=,
        //           errors 35804=, checks 35805=" (also to ts3native.log for the queue's logRequire)
        public static object AlchemyReserveCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("alchemyreserve");
            string counters = "would 35800=" + c[35800] + ", fixed 35801=" + c[35801] + ", refused 35802=" + c[35802] + ", in use 35803=" + c[35803]
                + ", errors 35804=" + c[35804] + ", checks 35805=" + c[35805];
            if (what == "result")
            {
                string line = "alchemyreserve result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "alchemyreserve <run|result>";
            List<int> o = AlrOrder(new string[] { "Any", "Red Toadstools", "" });
            List<int> o2 = AlrOrder(new string[] { "Any", "Any", "Gem" });
            bool rows = o.Count == 2 && o[0] == 1 && o[1] == 0 && o2.Count == 3 && o2[0] == 2 && o2[1] == 0 && o2[2] == 1
                && AlrVerdict(true, true, true) == 0 && AlrVerdict(false, false, true) == 0 && AlrVerdict(true, false, false) == 1
                && AlrVerdict(true, false, true) == 2;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "alchemyreserve check (switch " + (on ? "on" : "off") + ", MixPotion " + (sAlrMix != null ? "found" : "MISSING") + "): rows=" + rows
                + "; verdict: " + verdict + "; " + counters;
        }
    }
}
