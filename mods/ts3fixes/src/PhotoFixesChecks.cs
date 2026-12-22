namespace Ts3Fixes
{
    // Harness checks of PhotoFixes.cs (docs/7501). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PhotoCollectionsCheck(string what) { return WpCheck("photocollections", what, kWpColl); }
        public static object PhotoTripCountCheck(string what) { return WpCheck("phototripcount", what, kWpTrip); }
        public static object PhotoWorldNameCheck(string what) { return WpCheck("photoworldname", what, kWpName); }
        public static object PhotoSubjectGoneCheck(string what) { return WpCheck("photosubjectgone", what, kWpGone); }
        public static object PhotoScoreStuckCheck(string what) { return WpCheck("photoscorestuck", what, kWpStuck); }
        public static object PhotoRawScoreCheck(string what) { return WpCheck("photorawscore", what, kWpRaw); }
        public static object PhotoTellNowCheck(string what) { return WpCheck("phototellnow", what, kWpTell); }
        public static object PhotoAndCheck(string what) { return WpCheck("photoand", what, kWpAnd); }
        public static object PhotoFastScoreCheck(string what) { return WpCheck("photofastscore", what, kWpFast); }

        // would / fixed / errors are three slots in a row
        static object WpCheck(string sw, string what, int would)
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
            bool rows = WpWrongWorld(true, null, "a") && WpWrongWorld(true, "a", "a") && !WpWrongWorld(true, "b", "a") && !WpWrongWorld(false, "a", "a") && WpBoth(null, new System.Collections.Generic.List<int>(new int[] { 1, 2 })).Count == 2 && WpBoth(new System.Collections.Generic.List<int>(new int[] { 1 }), new System.Collections.Generic.List<int>(new int[] { 2, 1 })).Count == 1 && WpBoth(new System.Collections.Generic.List<int>(new int[] { 2, 1 }), new System.Collections.Generic.List<int>(new int[] { 1 })).Count == 1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
