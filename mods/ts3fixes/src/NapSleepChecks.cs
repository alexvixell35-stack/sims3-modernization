namespace Ts3Fixes
{
    // Harness checks of NapSleep.cs (docs/12314). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line with the switch and its counters (also to ts3native.log)
        public static object LoungenapsleepCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("loungenapsleep");
            if (what == "result")
                return NpsLine("loungenapsleep result (switch " + (on ? "on" : "off") + "): would " + kNpsMark + "=" + c[kNpsMark] + ", fixed " + (kNpsMark + 1) + "=" + c[kNpsMark + 1]
                    + ", errors " + (kNpsMark + 2) + "=" + c[kNpsMark + 2] + ", ended " + c[kNpsMark + 3] + ", cleanup " + c[kNpsMark + 4] + ", save " + c[kNpsMark + 5]);
            if (what != "run") return "loungenapsleep <run|result>";
            bool rows = NpsShouldMark(true, true, false) && !NpsShouldMark(true, true, true) && !NpsShouldMark(false, true, false) && !NpsShouldMark(true, false, false)
                && NpsShouldClear(true, true, true) && !NpsShouldClear(false, true, true) && !NpsShouldClear(true, false, true) && !NpsShouldClear(true, true, false);
            return "loungenapsleep check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", cleanup hook=" + sNpsEnds + "; verdict: " + (!rows || !sNpsEnds ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }

        public static object RocknapdoneCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("rocknapdone");
            if (what == "result")
                return NpsLine("rocknapdone result (switch " + (on ? "on" : "off") + "): would " + kNpsDone + "=" + c[kNpsDone] + ", fixed " + (kNpsDone + 1) + "=" + c[kNpsDone + 1]
                    + ", errors " + (kNpsDone + 2) + "=" + c[kNpsDone + 2]);
            if (what != "run") return "rocknapdone <run|result>";
            bool rows = NpsReward(true, true) && !NpsReward(true, false) && NpsReward(false, false) && NpsReward(false, true);
            return "rocknapdone check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }

        static object NpsLine(string line) { DiagLine(line); return line; }
    }
}
