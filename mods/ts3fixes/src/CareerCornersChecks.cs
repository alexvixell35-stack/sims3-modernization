namespace Ts3Fixes
{
    // Harness checks of CareerCorners.cs (docs/9204). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RenocarownerCheck(string what) { return CcrCheck("renocarowner", what, kCcrCar); }
        public static object EmergencyflagCheck(string what) { return CcrCheck("emergencyflag", what, kCcrFlag); }
        public static object SelfmakeoverCheck(string what) { return CcrCheck("selfmakeover", what, kCcrSelf); }
        public static object FilmguestsCheck(string what) { return CcrCheck("filmguests", what, kCcrGuests); }
        public static object JobfiredCheck(string what) { return CcrCheck("jobfired", what, kCcrFired); }

        // would / fixed / errors are three slots in a row
        static object CcrCheck(string sw, string what, int would)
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
            bool rows = CcrCancelled(true, true, false) && !CcrCancelled(true, true, true) && !CcrCancelled(true, false, false) && !CcrCancelled(false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
