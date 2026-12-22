namespace Ts3Fixes
{
    // resortsparewait harness check (docs/2811). Read-only.
    public static partial class Fixes
    {
        // ResortSpareWaitCheck run: the rule rows of RswDecide.
        //   result  one line "resortsparewait result (switch on|off): would 30210=, fixed 30211=, fallback 30212=, errors 30213="
        //           (also to ts3native.log for the queue's logRequire)
        public static object ResortSpareWaitCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("resortsparewait");
            string counters = "would 30210=" + c[kRswWould] + ", fixed 30211=" + c[kRswFixed] + ", fallback 30212=" + c[kRswFallback] + ", errors 30213=" + c[kRswErrors];
            if (what == "result")
            {
                string line = "resortsparewait result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "resortsparewait <run|result>";
            bool rows = RswDecide(true, true, false) == 1 && RswDecide(true, true, true) == 0 && RswDecide(true, false, false) == 0
                && RswDecide(false, true, false) == 0;
            return "resortsparewait check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
