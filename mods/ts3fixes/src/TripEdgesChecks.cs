namespace Ts3Fixes
{
    // Harness checks of TripEdges.cs (docs/12252). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PartytripendCheck(string what) { return TpeCheck("partytripend", what, kTpeParty); }
        public static object ForeignvisittripCheck(string what) { return TpeCheck("foreignvisittrip", what, kTpeVisit); }
        public static object SvctravelreorderCheck(string what) { return TpeCheck("svctravelreorder", what, kTpeOrder); }

        // would / fixed / errors are three slots in a row
        static object TpeCheck(string sw, string what, int would)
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
            bool rows = TpeDue(true, true, false, false) && !TpeDue(false, true, false, false) && !TpeDue(true, false, false, false) && !TpeDue(true, true, true, false) && !TpeDue(true, true, false, true) && TpeKeep(false, true, 0, 0, false, false) && !TpeKeep(false, false, 0, 0, false, false) && !TpeKeep(true, true, 0, 0, false, false) && !TpeKeep(false, true, 1, 0, false, false) && !TpeKeep(false, true, 0, 1, false, false) && !TpeKeep(false, true, 0, 0, true, false) && !TpeKeep(false, true, 0, 0, false, true) && TpeStay(false, false, false) && TpeStay(false, false, true) && !TpeStay(true, true, false) && TpeStay(true, true, true) && !TpeStay(true, false, true) && TpeAgain(true, true, true) && !TpeAgain(true, true, false) && TpeAgain(true, false, false) && !TpeAgain(false, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
