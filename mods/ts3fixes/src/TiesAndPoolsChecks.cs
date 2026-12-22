namespace Ts3Fixes
{
    // Harness checks of TiesAndPools.cs (docs/11603). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SiblingsafterparentsCheck(string what) { return TapCheck("siblingsafterparents", what, kTapSiblings); }
        public static object StepfamilyrulesCheck(string what) { return TapCheck("stepfamilyrules", what, kTapStep); }
        public static object DipperlistnullCheck(string what) { return TapCheck("dipperlistnull", what, kTapDipper); }
        public static object BreathownCheck(string what) { return TapCheck("breathown", what, kTapBreath); }

        // would / fixed / errors are three slots in a row
        static object TapCheck(string sw, string what, int would)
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
            bool rows = TapWrite(0, 0, false) && !TapWrite(1, 0, false) && !TapWrite(0, 0, true) && TapMixed(false, true, false) && !TapMixed(true, true, false) && !TapMixed(false, true, true) && !TapMixed(false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
