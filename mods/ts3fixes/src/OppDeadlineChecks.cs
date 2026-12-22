namespace Ts3Fixes
{
    // Harness checks of OppDeadline.cs (docs/10703). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OppdeadlinetripCheck(string what) { return OdtCheck("oppdeadlinetrip", what, kOdtTime); }

        // would / fixed / errors are three slots in a row
        static object OdtCheck(string sw, string what, int would)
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
            bool rows = OdtRule(false, false, true, true) == 1 && OdtRule(false, true, true, true) == 2 && OdtRule(true, false, true, true) == 3 && OdtRule(true, true, true, true) == 3 && OdtRule(true, false, false, true) == 2 && OdtRule(true, false, false, false) == 0
                && OdtHold(100, 1000, 500, 70) == 1500 && OdtHold(103, 1000, 500, 70) == 1503 && OdtHold(2000, 1000, 500, 70) >= 1500 && (OdtHold(2000, 1000, 500, 70) - 2000) % 70 == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
