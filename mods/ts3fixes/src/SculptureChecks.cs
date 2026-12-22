namespace Ts3Fixes
{
    // Harness checks of Sculpture.cs (docs/8200). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SculptopppayCheck(string what) { return HscCheck("sculptopppay", what, kHscPay); }
        public static object SculptfinishedkeepCheck(string what) { return HscCheck("sculptfinishedkeep", what, kHscFin); }
        public static object IcemeltkeepCheck(string what) { return HscCheck("icemeltkeep", what, kHscMelt); }
        public static object SculptstuckdoneCheck(string what) { return HscCheck("sculptstuckdone", what, kHscStuck); }
        public static object SculptclockresetCheck(string what) { return HscCheck("sculptclockreset", what, kHscClock); }
        public static object NpcsculptsellCheck(string what) { return HscCheck("npcsculptsell", what, kHscSell); }

        // would / fixed / errors are three slots in a row
        static object HscCheck(string sw, string what, int would)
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
            bool rows = HscPay(1000, 1.25f) == 1250 && HscFinished(true, true, false) && HscFinished(false, false, false) && !HscFinished(true, false, false) && !HscFinished(false, false, true)
                && HscSurelyDone(false, false, false, false) && !HscSurelyDone(false, true, false, false) && !HscSurelyDone(false, false, true, false) && !HscSurelyDone(true, false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
