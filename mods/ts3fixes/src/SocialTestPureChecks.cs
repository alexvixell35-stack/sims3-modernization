namespace Ts3Fixes
{
    // Harness checks of SocialTestPure.cs (docs/7004). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SocialTestPureCheck(string what) { return StpCheck("socialtestpure", what, kStpPure); }
        public static object MermaidTestFirstCheck(string what) { return StpCheck("mermaidtestfirst", what, kStpFirst); }

        // would / fixed / errors are three slots in a row
        static object StpCheck(string sw, string what, int would)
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
            bool rows = StpNew(true, false, false) && !StpNew(true, true, false) && !StpNew(false, false, false) && !StpNew(true, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
