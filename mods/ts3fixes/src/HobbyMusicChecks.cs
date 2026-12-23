namespace Ts3Fixes
{
    // Harness checks of HobbyMusic.cs (docs/8204). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LasttipCheck(string what) { return HmuCheck("lasttip", what, kHmuTip); }
        public static object HarpcolorkeepCheck(string what) { return HmuCheck("harpcolorkeep", what, kHmuHarp); }
        public static object JamstereofreeCheck(string what) { return HmuCheck("jamstereofree", what, kHmuStereo); }
        public static object ViolinsoundstopCheck(string what) { return HmuCheck("violinsoundstop", what, kHmuViolin); }
        public static object ReadsleepgainCheck(string what) { return HmuCheck("readsleepgain", what, kHmuSleep); }
        public static object SheetrelearnCheck(string what) { return HmuCheck("sheetrelearn", what, kHmuSheet); }

        // would / fixed / errors are three slots in a row
        static object HmuCheck(string sw, string what, int would)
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
            bool rows = HmuViolinHeld(true) && !HmuViolinHeld(false) && HmuOwes(1, true, true) && !HmuOwes(0, true, true) && !HmuOwes(2, true, true) && !HmuOwes(1, false, true) && !HmuOwes(1, true, false)
                && HmuForgotten(1, false, false) && !HmuForgotten(0, false, false) && !HmuForgotten(1, true, false) && !HmuForgotten(2, false, true)
                && HmuUntaught(true, false, false) && !HmuUntaught(true, true, false) && !HmuUntaught(true, false, true) && !HmuUntaught(false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
