namespace Ts3Fixes
{
    // Harness checks of IslandRest.cs (docs/8305). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RefugechainCheck(string what) { return IrsCheck("refugechain", what, kIrsChain); }
        public static object ResortnopoolCheck(string what) { return IrsCheck("resortnopool", what, kIrsPool); }

        // would / fixed / errors are three slots in a row
        static object IrsCheck(string sw, string what, int would)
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
            bool rows = IrsNext(new bool[] { false, false }) == 0 && IrsNext(new bool[] { true, false, true }) == 1 && IrsNext(new bool[] { true, true }) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
