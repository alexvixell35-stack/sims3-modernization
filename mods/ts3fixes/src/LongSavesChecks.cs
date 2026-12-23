namespace Ts3Fixes
{
    // Harness checks of LongSaves.cs (docs/12302). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TeddylimitCheck(string what) { return LngCheck("teddylimit", what, kLngTeddy); }
        public static object UnicornfoalkeepCheck(string what) { return LngCheck("unicornfoalkeep", what, kLngFoal); }
        public static object ElderoffworldCheck(string what) { return LngCheck("elderoffworld", what, kLngHidden); }
        public static object ElderserviceCheck(string what) { return LngCheck("elderservice", what, kLngService); }
        public static object NomausoleumdeadCheck(string what) { return LngCheck("nomausoleumdead", what, kLngDead); }
        public static object MinisimhomeCheck(string what) { return LngCheck("minisimhome", what, kLngMini); }

        // would / fixed / errors are three slots in a row
        static object LngCheck(string sw, string what, int would)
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
            bool rows = LngPastEnd(7, 7) && !LngPastEnd(6, 7) && LngPadded(new int[] { 5, 4 }, 2).Length == 3 && LngPadded(new int[] { 5, 4 }, 2)[1] == 4 && LngPadded(new int[] { 5, 4 }, 2)[2] == int.MinValue && LngElderSlot(true, false, false, true, false) == kLngHidden && LngElderSlot(true, false, false, false, true) == kLngService && LngElderSlot(true, false, true, true, false) == 0 && LngElderSlot(true, true, false, true, false) == 0 && LngElderSlot(false, false, false, true, false) == 0 && LngElderSlot(true, false, false, false, false) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
