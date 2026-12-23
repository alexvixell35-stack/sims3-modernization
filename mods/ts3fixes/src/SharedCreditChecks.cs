namespace Ts3Fixes
{
    // Harness checks of SharedCredit.cs (docs/12250). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object WoohoobathbothCheck(string what) { return ShcrCheck("woohoobathboth", what, kShcrBath); }
        public static object PhotoboothbothCheck(string what) { return ShcrCheck("photoboothboth", what, kShcrBooth); }
        public static object FireworkcancelCheck(string what) { return ShcrCheck("fireworkcancel", what, kShcrShow); }
        public static object RoutinegnomeCheck(string what) { return ShcrCheck("routinegnome", what, kShcrGnome); }
        public static object BoothrefundCheck(string what) { return ShcrCheck("boothrefund", what, kShcrRefund); }

        // would / fixed / errors are three slots in a row
        static object ShcrCheck(string sw, string what, int would)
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
            string[] put = ShcrNames(new string[] { "GardenGnome", kShcrWrong });
            bool rows = ShcrCredits(true, true, true, false) && ShcrCredits(true, true, false, true) && !ShcrCredits(false, true, true, true) && !ShcrCredits(true, false, true, true) && !ShcrCredits(true, true, false, false)
                && ShcrRefunds(true, false) && !ShcrRefunds(true, true) && !ShcrRefunds(false, false)
                && put != null && put.Length == 2 && put[0] == "GardenGnome" && put[1] == kShcrRight && ShcrNames(put) == null && ShcrNames(null) == null;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
