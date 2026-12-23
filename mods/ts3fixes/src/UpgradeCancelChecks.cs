namespace Ts3Fixes
{
    // Harness checks of UpgradeCancel.cs (docs/12265). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object UpgradecancelCheck(string what) { return UpcnCheck("upgradecancel", what, kUpcnShock); }
        public static object RilecrowdCheck(string what) { return UpcnCheck("rilecrowd", what, kUpcnRile); }
        public static object UrinalpreferCheck(string what) { return UpcnCheck("urinalprefer", what, kUpcnUrinal); }

        // would / fixed / errors are three slots in a row
        static object UpcnCheck(string sw, string what, int would)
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
            bool rows = UpcnEarly(true, 20f, 1f, 5f) && !UpcnEarly(true, 20f, 1f, 20f) && !UpcnEarly(true, 20f, 1f, 21f) && !UpcnEarly(false, 20f, 1f, 5f)
                && !UpcnEarly(true, 1f, 1f, 0.5f) && !UpcnEarly(true, 0.4f, 0.4f, 0.1f)
                && UpcnMayReact(false) && !UpcnMayReact(true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
