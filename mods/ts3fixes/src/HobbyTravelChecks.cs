namespace Ts3Fixes
{
    // Harness checks of HobbyTravel.cs (docs/8201). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RidingjumpkeepCheck(string what) { return HtvCheck("ridingjumpkeep", what, kHtvJump); }
        public static object BiographykeepCheck(string what) { return HtvCheck("biographykeep", what, kHtvBio); }
        public static object PortraitkeepCheck(string what) { return HtvCheck("portraitkeep", what, kHtvPor); }

        // would / fixed / errors are three slots in a row
        static object HtvCheck(string sw, string what, int would)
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
            bool rows = HtvLost(new uint[] { 1u, 0u }, new uint[] { 0u, 0u }) && !HtvLost(new uint[] { 1u }, new uint[] { 1u }) && !HtvLost(null, null)
                && HtvOnlySubject(true, true, true) && !HtvOnlySubject(true, false, true) && !HtvOnlySubject(true, true, false) && !HtvOnlySubject(false, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
