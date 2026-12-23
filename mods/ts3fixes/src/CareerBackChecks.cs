namespace Ts3Fixes
{
    // Harness checks of CareerBack.cs (docs/12330). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RaidbackCheck(string what) { return CrbkCheck("raidback", what, kCrbkRaid); }
        public static object NewsstoryagentCheck(string what) { return CrbkCheck("newsstoryagent", what, kCrbkAgent); }
        public static object NewsstorykeepCheck(string what) { return CrbkCheck("newsstorykeep", what, kCrbkKeep); }

        static object CrbkCheck(string sw, string what, int would)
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
            bool rows;
            if (would == kCrbkRaid) rows = sCrbkRaid != null && CrbkRaidMissing("RaidCriminals", false) && !CrbkRaidMissing("RaidCriminals", true) && !CrbkRaidMissing("UnlockPoliceCar", false) && !CrbkRaidMissing(null, false);
            else rows = CrbkTopicBy(true, false, true, false, false) == 2 && CrbkTopicBy(true, false, true, false, true) == 2 && CrbkTopicBy(true, false, true, true, false) == 0
                && CrbkTopicBy(false, true, true, false, true) == 1 && CrbkTopicBy(false, true, true, false, false) == 2 && CrbkTopicBy(false, true, false, false, false) == 1 && CrbkTopicBy(false, false, true, false, true) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
