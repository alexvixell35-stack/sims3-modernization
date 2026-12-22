namespace Ts3Fixes
{
    // Harness checks of CampusFixes.cs (docs/8504). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object WelcomekitkeepCheck(string what) { return CmpCheck("welcomekitkeep", what, kCmpKit); }
        public static object KegcopjoinCheck(string what) { return CmpCheck("kegcopjoin", what, kCmpCop); }
        public static object NopolicestationCheck(string what) { return CmpCheck("nopolicestation", what, kCmpNoStation); }
        public static object BikerackgoneCheck(string what) { return CmpCheck("bikerackgone", what, kCmpRack); }
        public static object GroupstudyitemCheck(string what) { return CmpCheck("groupstudyitem", what, kCmpStudy); }

        // would / fixed / errors are three slots in a row
        static object CmpCheck(string sw, string what, int would)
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
            bool rows = CmpFree(true, true, false, false) && CmpFree(true, false, true, false) && !CmpFree(true, false, true, true) && !CmpFree(true, false, false, false) && !CmpFree(false, false, false, false)
                && CmpJoined(true, false) && !CmpJoined(false, false) && !CmpJoined(true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
