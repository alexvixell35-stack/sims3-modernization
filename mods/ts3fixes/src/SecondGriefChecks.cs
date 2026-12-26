namespace Ts3Fixes
{
    // Harness checks of SecondGrief.cs (docs/12224). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SecondgriefCheck(string what) { return SgrCheck("secondgrief", what, kSgrGrief); }

        public static object WitnessgriefCheck(string what) { return what == "result" ? SgrCheck("witnessgrief", what, kWgrGrief) : "witnessgrief <result>"; }

        public static object WidowgraveCheck(string what) { return what == "result" ? SgrCheck("widowgrave", what, kWgvVisit) : "widowgrave <result>"; }

        // For witnessgrief-force: the walk to the dead counts as failed for this Sim (0 = nobody).
        public static void WitnessgriefNoWay(ulong sim) { sWgrNoWay = sim; }

        // would / fixed / errors are three slots in a row
        static object SgrCheck(string sw, string what, int would)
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
            bool rows = SgrValue(-12, -50) == -50 && SgrValue(-50, -40) == -50 && SgrNewName(true, false) && !SgrNewName(true, true) && SgrNewName(false, true) && SgrNewName(false, false) && SgrFresh(true, -50, -40) && !SgrFresh(false, -50, -40) && SgrFresh(false, -12, -40);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
