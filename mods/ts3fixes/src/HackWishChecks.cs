namespace Ts3Fixes
{
    // Harness checks of HackWish.cs (docs/9104). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object HackhoursCheck(string what) { return HwpCheck("hackhours", what, kHwpHack); }
        public static object WishperfectCheck(string what) { return HwpCheck("wishperfect", what, kHwpWish); }

        // would / fixed / errors are three slots in a row
        static object HwpCheck(string sw, string what, int would)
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
            bool rows = HwpWhizHack(0, true, true) && !HwpWhizHack(1, true, true) && !HwpWhizHack(0, true, false) && HwpWaits(true, true, false) && !HwpWaits(true, true, true) && !HwpWaits(false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
