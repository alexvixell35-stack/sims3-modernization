namespace Ts3Fixes
{
    // Harness checks of BoardingReturn.cs (docs/8702). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BoardinggiftsCheck(string what) { return BsgCheck("boardinggifts", what, kBsgGift); }
        public static object InventoryrefusedCheck(string what) { return BsgCheck("inventoryrefused", what, kBsgKeep); }
        public static object BoardingschoolleaveCheck(string what) { return BsgCheck("boardingschoolleave", what, kBsgLeave); }
        public static object ScavengeragainCheck(string what) { return BsgCheck("scavengeragain", what, kBsgHunt); }

        // would / fixed / errors are three slots in a row
        static object BsgCheck(string sw, string what, int would)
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
            bool rows = BsgRearm(true, true, 0f) && !BsgRearm(false, true, 0f) && !BsgRearm(true, false, 0f) && !BsgRearm(true, true, 5f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
