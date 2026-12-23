namespace Ts3Fixes
{
    // Harness checks of RoomiePets.cs (docs/12288). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PetadoptcallerCheck(string what) { return RmpCheck("petadoptcaller", what, kRmpPet); }
        public static object RoommatemarkgoneCheck(string what) { return RmpCheck("roommatemarkgone", what, kRmpMark); }
        public static object WoohooresetendCheck(string what) { return RmpCheck("woohooresetend", what, kRmpWoo); }

        // would / fixed / errors are three slots in a row
        static object RmpCheck(string sw, string what, int would)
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
            bool rows = RmpNotTheCaller(true, true, false) && !RmpNotTheCaller(true, false, false) && !RmpNotTheCaller(true, true, true) && !RmpNotTheCaller(false, true, false)
                && RmpStuckMark(true, false, false) && !RmpStuckMark(false, false, false) && !RmpStuckMark(true, true, false) && !RmpStuckMark(true, false, true)
                && RmpActLeft(true, true) && !RmpActLeft(false, true) && !RmpActLeft(true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
