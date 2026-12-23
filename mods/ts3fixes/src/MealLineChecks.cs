namespace Ts3Fixes
{
    // Harness checks of MealLine.cs (docs/12268). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MealeighthCheck(string what) { return MlqCheck("mealeighth", what, kMlqMeal); }
        public static object BuyorderCheck(string what) { return MlqCheck("buyorder", what, kMlqBuy); }

        // would / fixed / errors are three slots in a row
        static object MlqCheck(string sw, string what, int would)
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
            bool rows = MlqLength(7, 8) == 8 && MlqLength(11, 12) == 12 && MlqLength(8, 8) == 8 && MlqLength(3, 8) == 3 && MlqLength(0, 1) == 0
                && MlqPlace(new bool[] { false, false, true }, 1) == 2 && MlqPlace(new bool[] { false, false, true, false }, 1) == 2
                && MlqPlace(new bool[] { false, false, true, false, true }, 1) == 4 && MlqPlace(new bool[] { false, false, false }, 1) == 1
                && MlqPlace(new bool[] { true, false }, 1) == 1 && MlqPlace(new bool[] { false }, 0) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
