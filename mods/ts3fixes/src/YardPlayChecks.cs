namespace Ts3Fixes
{
    // Harness checks of YardPlay.cs (docs/12261). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CatchguestsCheck(string what) { return YrdCheck("catchguests", what, kYrdCatch); }
        public static object TimeoutneedsCheck(string what) { return YrdCheck("timeoutneeds", what, kYrdTime); }
        public static object BakesalestayCheck(string what) { return YrdCheck("bakesalestay", what, kYrdStay); }
        public static object ToyfootprintCheck(string what) { return YrdCheck("toyfootprint", what, kYrdToy); }
        public static object BakesalereturnCheck(string what) { return YrdCheck("bakesalereturn", what, kYrdBack); }

        // would / fixed / errors are three slots in a row
        static object YrdCheck(string sw, string what, int would)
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
            bool rows = YrdMayAsk(true, false, false, false) && YrdMayAsk(false, true, true, false) && YrdMayAsk(false, false, true, true)
                && !YrdMayAsk(false, false, true, false) && !YrdMayAsk(false, false, false, true)
                && YrdExcused(false, true, true, false) && YrdExcused(false, true, false, true) && !YrdExcused(true, true, true, true)
                && !YrdExcused(false, true, false, false) && !YrdExcused(false, false, true, false)
                && YrdStuck(false, true, false) && !YrdStuck(true, true, false) && !YrdStuck(false, true, true) && !YrdStuck(false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
