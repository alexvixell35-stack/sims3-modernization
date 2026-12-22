namespace Ts3Fixes
{
    // Harness checks of SocialGains.cs (docs/10200). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object DjsocialgainCheck(string what) { return SgnCheck("djsocialgain", what, kSgnDj); }
        public static object AirguitargainCheck(string what) { return SgnCheck("airguitargain", what, kSgnGuitar); }
        public static object TabletworkgainCheck(string what) { return SgnCheck("tabletworkgain", what, kSgnTablet); }
        public static object SocialgainstopCheck(string what) { return SgnCheck("socialgainstop", what, kSgnSocial); }

        // would / fixed / errors are three slots in a row
        static object SgnCheck(string sw, string what, int would)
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
            bool rows = SgnLeft(0f, 5f) == 5f && SgnLeft(3f, 5f) == 2f && SgnLeft(5f, 5f) == 0f && SgnLeft(5f, 0f) == 0f
                && SgnStray(5f, true, false) && SgnStray(5f, false, false) && !SgnStray(5f, true, true) && !SgnStray(0f, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
