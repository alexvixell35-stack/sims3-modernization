namespace Ts3Fixes
{
    // Harness checks of WinterGames.cs (docs/8901). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OnlinedatekeptCheck(string what) { return WgmCheck("onlinedatekept", what, kWgmDate); }
        public static object SnowtargetwaitCheck(string what) { return WgmCheck("snowtargetwait", what, kWgmTarget); }
        public static object SnowangelorderCheck(string what) { return WgmCheck("snowangelorder", what, kWgmAngel); }
        public static object CouplespinbothCheck(string what) { return WgmCheck("couplespinboth", what, kWgmSpin); }

        // would / fixed / errors are three slots in a row
        static object WgmCheck(string sw, string what, int would)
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
            bool rows = WgmLost(1, false, false) && WgmLost(1, true, false) && !WgmLost(1, true, true) && !WgmLost(0, false, false)
                && WgmNoPlace(true, false, true, 2) && WgmNoPlace(true, true, false, 2) && !WgmNoPlace(true, true, true, 2) && !WgmNoPlace(true, false, false, 1) && !WgmNoPlace(false, false, false, 2);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
