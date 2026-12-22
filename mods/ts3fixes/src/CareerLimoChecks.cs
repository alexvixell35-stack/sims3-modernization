namespace Ts3Fixes
{
    // careerlimo / careerlimosweep harness check (docs/4700).
    public static partial class Fixes
    {
        // CareerLimoCheck run     the rule rows (pure helpers), no world change
        //                 result  "careerlimo result (switch on|off): would 41801=<n>, fixed 41800=<n>, performer cars destroyed
        //                         41803=<n>, reached 41804=<n>, errors 41802=<n>", also to ts3native.log
        //                 sweep   two sweep passes now (the first marks, the second acts), then
        //                         "careerlimosweep result (switch on|off): would 41806=<n>, fixed 41805=<n>, marked 41807=<n>,
        //                         passes 41808=<n>, errors 41802=<n>", also to ts3native.log
        public static object CareerLimoCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "careerlimo result (switch " + (ShortcutOn("careerlimo") ? "on" : "off") + "): would 41801=" + c[kClWould] + ", fixed 41800=" + c[kClFixed]
                    + ", performer cars destroyed 41803=" + c[kClPerfDestroyed] + ", reached 41804=" + c[kClReached] + ", errors 41802=" + c[kClErrors];
                DiagLine(line);
                return line;
            }
            if (what == "sweep")
            {
                ClSweep();
                ClSweep();
                string line = "careerlimosweep result (switch " + (ShortcutOn("careerlimosweep") ? "on" : "off") + "): would 41806=" + c[kClSwWould] + ", fixed 41805=" + c[kClSwFixed]
                    + ", marked 41807=" + c[kClSwMarked] + ", passes 41808=" + c[kClSwPasses] + ", errors 41802=" + c[kClErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "careerlimo <run|result|sweep>";
            bool rows = ClDrop(false, false, false, true) && !ClDrop(true, false, false, true) && !ClDrop(false, true, false, true) && !ClDrop(false, false, true, true) && !ClDrop(false, false, false, false)
                && ClOrphan(false, false, false, false, 0, false, true, false) && !ClOrphan(true, false, false, false, 0, false, true, false) && !ClOrphan(false, true, false, false, 0, false, true, false)
                && !ClOrphan(false, false, true, false, 0, false, true, false) && !ClOrphan(false, false, false, true, 0, false, true, false) && !ClOrphan(false, false, false, false, 1, false, true, false)
                && !ClOrphan(false, false, false, false, 0, true, true, false) && !ClOrphan(false, false, false, false, 0, false, false, false) && !ClOrphan(false, false, false, false, 0, false, true, true)
                && ClSweepAnswer(false, 0, true) == 0 && ClSweepAnswer(true, kClSweepCap, true) == 0 && ClSweepAnswer(true, 0, false) == 1 && ClSweepAnswer(true, 0, true) == 2;
            return "careerlimo check: rows=" + rows + ", probe idle " + (sClProbe == null) + "; verdict: " + (rows && sClProbe == null ? "OK" : "UNEXPECTED")
                + "; fixed 41800=" + c[kClFixed] + ", would 41801=" + c[kClWould] + ", sweep fixed 41805=" + c[kClSwFixed] + ", sweep would 41806=" + c[kClSwWould] + ", errors 41802=" + c[kClErrors];
        }
    }
}
