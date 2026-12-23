namespace Ts3Fixes
{
    // Harness checks of JukeboxFix.cs (docs/12264). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object JukestayCheck(string what) { return JbxCheck("jukestay", what, kJbxStay); }
        public static object PlaylistcancelCheck(string what) { return JbxCheck("playlistcancel", what, kJbxCancel); }
        public static object PlaylistfirstCheck(string what) { return JbxCheck("playlistfirst", what, kJbxFirst); }
        public static object JukecouplesCheck(string what) { return JbxCheck("jukecouples", what, kJbxCouple); }
        public static object JukesilentCheck(string what) { return JbxCheck("jukesilent", what, kJbxSilent); }
        public static object DjsilentCheck(string what) { return JbxCheck("djsilent", what, kJbxDj); }

        static object JbxCheck(string sw, string what, int would)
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
            bool rows = JbxMute(true, false, false, false) && !JbxMute(false, false, false, false) && !JbxMute(true, true, false, false) && !JbxMute(true, false, true, false) && !JbxMute(true, false, false, true)
                && JbxPlace(true, false, 0, 0) == -1 && JbxPlace(true, true, 3, 0) == -1 && JbxPlace(false, true, 3, 0) == 3 && JbxPlace(false, true, -1, 0) == -1 && JbxPlace(false, false, 0, 0) == 0 && JbxPlace(false, true, 3, 2) == 2;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
