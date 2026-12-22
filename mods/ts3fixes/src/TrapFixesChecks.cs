namespace Ts3Fixes
{
    // Harness checks of TrapFixes.cs (docs/7602). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TorchedSharedCheck(string what) { return WtpCheck("torchedshared", what, kWtpTorch); }
        public static object TrapLoadKeepCheck(string what) { return WtpCheck("traploadkeep", what, kWtpLoad); }
        public static object HiddenSwitchCountCheck(string what) { return WtpCheck("hiddenswitchcount", what, kWtpHidden); }
        public static object SwitchResetNearCheck(string what) { return WtpCheck("switchresetnear", what, kWtpNear); }
        public static object ShellDoorStingCheck(string what) { return WtpCheck("shelldoorsting", what, kWtpDoor); }
        public static object StatueHoverOnceCheck(string what) { return WtpCheck("statuehoveronce", what, kWtpHover); }

        // would / fixed / errors are three slots in a row
        static object WtpCheck(string sw, string what, int would)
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
            bool rows = WtpWatches(3, true) && WtpWatches(1, false) && WtpWatches(2, false) && !WtpWatches(2, true) && !WtpWatches(0, false) && !WtpWatches(4, false) && WtpOnSwitch(0.5f) && !WtpOnSwitch(1f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
