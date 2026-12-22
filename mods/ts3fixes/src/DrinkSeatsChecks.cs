namespace Ts3Fixes
{
    // Harness checks of DrinkSeats.cs (docs/10300, docs/10301). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CarryseatCheck(string what) { return DskCheck("carryseat", what, kDskCarry); }
        public static object DrinksitCheck(string what) { return DskCheck("drinksit", what, kDskDrink); }
        public static object TvsipCheck(string what) { return DskCheck("tvsip", what, kDskSip); }
        public static object GlassrowsCheck(string what) { return DskCheck("glassrows", what, kDskRows); }

        // would / fixed / errors are three slots in a row
        static object DskCheck(string sw, string what, int would)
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
            bool rows = DskSitFirst(1f, 0.5f) && !DskSitFirst(0f, 0f) && !DskSitFirst(1f, 1f) && DskRowsFor(true, true) && DskRowsFor(false, false) && !DskRowsFor(false, true)
                && DskSteps(true, true, true, true)[0] == 3 && DskSteps(true, false, false, false)[0] == 4 && DskSteps(false, false, true, true)[0] == 1
                && DskSteps(false, false, false, true)[0] == 2 && DskSteps(false, false, false, false)[0] == 0 && DskSteps(true, true, true, true)[3] == 5;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
