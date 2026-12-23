namespace Ts3Fixes
{
    // Harness checks of WaitClean.cs (docs/12295). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SkeletonkeepCheck(string what) { return WclCheck("skeletonkeep", what, kWclBone, WclMarkLost(true, false) && !WclMarkLost(true, true) && !WclMarkLost(false, false)); }
        public static object SamplekeptCheck(string what) { return WclCheck("samplekept", what, kWclSample, WclBrokenOff(true, false) && !WclBrokenOff(true, true) && !WclBrokenOff(false, false)); }

        // would / fixed / errors are three slots in a row
        static object WclCheck(string sw, string what, int would, bool rows)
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
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
