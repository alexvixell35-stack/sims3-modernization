namespace Ts3Fixes
{
    // Harness checks of FansAndRopes.cs (docs/10900). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FanwaitsCheck(string what) { return FanCheck("fanwaits", what, kFanWait); }
        public static object FanagainCheck(string what) { return FanCheck("fanagain", what, kFanAgain); }
        public static object RopesgroupCheck(string what) { return FanCheck("ropesgroup", what, kFanRopes); }

        // would / fixed / errors are three slots in a row
        static object FanCheck(string sw, string what, int would)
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
            bool rows = FanNext(false, true, true) == 2 && FanNext(true, true, false) == 0 && FanNext(true, false, true) == 0 && FanNext(true, false, false) == 1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
