namespace Ts3Fixes
{
    // Harness checks of DiverMermaid.cs (docs/11101). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MermaidleaveboatCheck(string what) { return DvmCheck("mermaidleaveboat", what, kDvmBoat); }
        public static object DivetiredCheck(string what) { return DvmCheck("divetired", what, kDvmTired); }
        public static object DiveagainCheck(string what) { return DvmCheck("diveagain", what, kDvmAgain); }

        // would / fixed / errors are three slots in a row
        static object DvmCheck(string sw, string what, int would)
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
            bool rows = DvmLadder(true, true, true, false) && !DvmLadder(false, true, true, false) && !DvmLadder(true, true, false, false) && !DvmLadder(true, true, true, true)
                && DvmRefuse(true, true, true, false) && !DvmRefuse(true, false, true, false) && !DvmRefuse(true, true, false, false) && !DvmRefuse(true, true, true, true) && !DvmRefuse(false, true, true, false)
                && DvmGoOn(true, true, false, false, true) && !DvmGoOn(false, true, false, false, true) && !DvmGoOn(true, false, false, false, true) && !DvmGoOn(true, true, true, false, true)
                && !DvmGoOn(true, true, false, true, true) && !DvmGoOn(true, true, false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
