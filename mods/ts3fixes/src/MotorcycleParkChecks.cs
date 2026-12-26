namespace Ts3Fixes
{
    // Harness checks of MotorcyclePark.cs (docs/8700). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MotodeathparkCheck(string what) { return MpkCheck("motodeathpark", what, kMpkDeath); }
        public static object MotoresetstayCheck(string what) { return MpkCheck("motoresetstay", what, kMpkReset); }
        public static object MotospacekeepCheck(string what) { return MpkCheck("motospacekeep", what, kMpkSpace); }
        public static object MotosnowCheck(string what) { return MpkCheck("motosnow", what, kMpkSnow); }

        // would / fixed / errors are three slots in a row
        static object MpkCheck(string sw, string what, int would)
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
            bool rows = MpkLend(true, true, false, false, false, false) && MpkLend(true, false, true, true, true, false) && !MpkLend(true, false, false, true, true, false)
                && !MpkLend(true, false, true, true, true, true) && !MpkLend(true, false, true, false, true, false) && !MpkLend(true, false, true, true, false, false) && !MpkLend(false, true, true, true, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
