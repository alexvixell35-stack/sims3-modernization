namespace Ts3Fixes
{
    // Harness checks of OldLeads.cs (docs/12292). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SkipwishsplitCheck(string what) { return OldsCheck("skipwishsplit", what, kOldsWish); }
        public static object RepairsmokeCheck(string what) { return OldsCheck("repairsmoke", what, kOldsSmoke); }
        public static object NectarshockCheck(string what) { return OldsCheck("nectarshock", what, kOldsNectar); }
        public static object ChewcancelCheck(string what) { return OldsCheck("chewcancel", what, kOldsChew); }
        public static object DigsitelastCheck(string what) { return OldsCheck("digsitelast", what, kOldsDig); }
        public static object RaccoonwishCheck(string what) { return OldsCheck("raccoonwish", what, kOldsRaccoon); }

        // would / fixed / errors are three slots in a row
        static object OldsCheck(string sw, string what, int would)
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
            bool rows = OldsOtherWish(1, kOldsSkipWork) && OldsOtherWish(2, kOldsSkipSchool) && !OldsOtherWish(1, kOldsSkipSchool) && !OldsOtherWish(2, kOldsSkipWork)
                && !OldsOtherWish(0, kOldsSkipWork) && !OldsOtherWish(0, kOldsSkipSchool) && !OldsOtherWish(1, 202586739u)
                && OldsFalseShock(false, true) && !OldsFalseShock(true, true) && !OldsFalseShock(false, false) && !OldsFalseShock(true, false)
                && OldsLeft(1) && !OldsLeft(0) && !OldsLeft(-1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
