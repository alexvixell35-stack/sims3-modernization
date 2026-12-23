namespace Ts3Fixes
{
    // Harness checks of CalledOff.cs (docs/12285). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BabymachineleftCheck(string what) { return CloCheck("babymachineleft", what, kCloBaby); }
        public static object MealguestleftCheck(string what) { return CloCheck("mealguestleft", what, kCloMeal); }

        // would / fixed / errors are three slots in a row
        static object CloCheck(string sw, string what, int would)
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
            bool rows = CloLeft(false, false, false) && CloLeft(false, true, true) && !CloLeft(false, true, false) && !CloLeft(true, false, false) && !CloLeft(true, true, true)
                && CloGone(false, false) && !CloGone(true, false) && !CloGone(false, true) && !CloGone(true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
