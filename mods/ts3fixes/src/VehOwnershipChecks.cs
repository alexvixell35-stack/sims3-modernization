namespace Ts3Fixes
{
    // joinboatlot / resvehdead harness checks (docs/6000). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object JoinBoatLotCheck(string what) { return VocCheck("joinboatlot", what, kJblWould, kJblFixed, kJblErrors); }
        public static object ResVehDeadCheck(string what) { return VocCheck("resvehdead", what, kRvdWould, kRvdFixed, kRvdErrors); }

        static object VocCheck(string sw, string what, int would, int fixd, int err)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + fixd + "=" + c[fixd]
                    + ", errors " + err + "=" + c[err];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = JblMoves(true, true, false) && !JblMoves(false, true, false) && !JblMoves(true, false, false) && !JblMoves(true, true, true)
                && RvdDead(true, true, false, false) && !RvdDead(true, false, false, true) && RvdDead(true, false, true, true) && !RvdDead(true, false, true, false) && !RvdDead(false, true, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
