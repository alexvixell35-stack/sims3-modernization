namespace Ts3Fixes
{
    // tvromancecry / stereorankties / tvbrokenrecheck / cpuwizshockcount harness checks (docs/5503). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TvRomanceCryCheck(string what) { return EmCheck("tvromancecry", what, kTrcWould, kTrcFixed, kTrcErrors); }
        public static object StereoRankTiesCheck(string what) { return EmCheck("stereorankties", what, kSrtWould, kSrtFixed, kSrtErrors); }
        public static object TvBrokenRecheckCheck(string what) { return EmCheck("tvbrokenrecheck", what, kTbrWould, kTbrFixed, kTbrErrors); }
        public static object CpuWizShockCountCheck(string what) { return EmCheck("cpuwizshockcount", what, kCwsWould, kCwsFixed, kCwsErrors); }

        static object EmCheck(string sw, string what, int would, int fixd, int err)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + fixd + "=" + c[fixd]
                    + ", errors " + err + "=" + c[err];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = TrcChannel("", "a") == "a" && TrcChannel("b", "a") == "b" && TrcChannel(null, "a") == "a"
                && SrtFullTie(false, 5, 5, true, true, 0, 0) && !SrtFullTie(true, 5, 5, true, true, 0, 0) && !SrtFullTie(false, 5, 6, true, true, 0, 0)
                && !SrtFullTie(false, 5, 5, true, false, 0, 0) && !SrtFullTie(false, 5, 5, true, true, 0, 1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
