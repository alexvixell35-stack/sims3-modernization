namespace Ts3Fixes
{
    // Harness checks of RestFixes.cs (docs/7903). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PinballresetCheck(string what) { return LnrCheck("pinballreset", what, kLnrPin); }
        public static object PanicswimyieldCheck(string what) { return LnrCheck("panicswimyield", what, kLnrSwim); }

        // would / fixed / errors are three slots in a row
        static object LnrCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = LnrStale(1, false) == 0 && LnrStale(2, false) == 1 && LnrStale(3, false) == 2 && LnrStale(2, true) == 0 && LnrIdlePass(true, 5, 5) && !LnrIdlePass(true, 5, 6) && !LnrIdlePass(false, 5, 5);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
