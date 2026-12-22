namespace Ts3Fixes
{
    // Harness checks of LateFinds.cs (docs/9705). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object DiveluckCheck(string what) { return LfdCheck("diveluck", what, kLfdDive); }
        public static object AgentearnedCheck(string what) { return LfdCheck("agentearned", what, kLfdAgent); }
        public static object AdvicewhyCheck(string what) { return LfdCheck("advicewhy", what, kLfdWhy); }

        // would / fixed / errors are three slots in a row
        static object LfdCheck(string sw, string what, int would)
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
            bool rows = LfdQuality(40f, 40f, 50f, 0f) == 0 && LfdQuality(40f, 40f, 10f, 50f) == 1 && LfdQuality(40f, 40f, 10f, 10f) == 2;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
