namespace Ts3Fixes
{
    // Harness checks of GradStuck.cs (docs/12301). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object GradstuckbatchCheck(string what) { return GsbCheck("gradstuckbatch", what, kGsbHeal); }

        // would / fixed / errors are three slots in a row
        static object GsbCheck(string sw, string what, int would)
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
            bool rows = GsbRule(true, true, false, false) == GsbFate.Leave && GsbRule(false, true, true, false) == GsbFate.TakeOut && GsbRule(false, false, true, true) == GsbFate.TakeOut && GsbRule(false, false, true, false) == GsbFate.Keep && GsbRule(false, false, false, false) == GsbFate.Silent && GsbHours(6.5f, 0.5f) == 6f && GsbHours(6.5f, 10.5f) == 20f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
