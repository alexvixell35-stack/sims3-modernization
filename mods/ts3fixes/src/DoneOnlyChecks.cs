namespace Ts3Fixes
{
    // Harness checks of DoneOnly.cs (docs/12293). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CleanwishdoneCheck(string what) { return DnwCheck("cleanwishdone", what, kDnwClean); }
        public static object RabbitwoohoofxCheck(string what) { return DnwCheck("rabbitwoohoofx", what, kDnwWoo); }
        public static object ScratchwearCheck(string what) { return DnwCheck("scratchwear", what, kDnwPost); }

        // would / fixed / errors are three slots in a row
        static object DnwCheck(string sw, string what, int would)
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
            bool rows = sw == "cleanwishdone" ? DnwCleaned(true, true) && DnwCleaned(false, false) && !DnwCleaned(false, true)
                : sw == "rabbitwoohoofx" ? DnwKeep(true, true) && !DnwKeep(true, false) && !DnwKeep(false, true)
                : DnwBroken(true, false) && !DnwBroken(true, true) && !DnwBroken(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
