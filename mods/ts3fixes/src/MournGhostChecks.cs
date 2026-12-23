namespace Ts3Fixes
{
    // Harness checks of MournGhost.cs (docs/12220). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MournghosthomeCheck(string what) { return MghCheck("mournghosthome", what, kMghMourn); }
        public static object GhosthomebackCheck(string what) { return MghCheck("ghosthomeback", what, kMghBack); }

        // would / fixed / errors are three slots in a row
        static object MghCheck(string sw, string what, int would)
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
            bool rows = MghKeep(false, true, true) && !MghKeep(true, true, true) && !MghKeep(false, false, true) && !MghKeep(false, true, false) && MghStranded(true, false, false, false) && !MghStranded(true, true, false, false) && !MghStranded(true, false, true, false) && !MghStranded(true, false, false, true) && !MghStranded(false, false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
