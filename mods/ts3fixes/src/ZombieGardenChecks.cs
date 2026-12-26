namespace Ts3Fixes
{
    // Harness checks of ZombieGarden.cs (docs/6700). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object GraaiinsDummyCheck(string what) { return ZgCheck("graaiinsdummy", what, kZgClean); }
        public static object GraaiinsSweepCheck(string what) { return ZgCheck("graaiinssweep", what, kZgSweep); }

        // would / fixed / errors are three slots in a row
        static object ZgCheck(string sw, string what, int would)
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
            bool rows = ZgOrphan(true, false, false, false, false, false) && !ZgOrphan(false, false, false, false, false, false) && !ZgOrphan(true, true, false, false, false, false)
                && !ZgOrphan(true, false, true, false, false, false) && !ZgOrphan(true, false, false, true, false, false) && !ZgOrphan(true, false, false, false, true, false)
                && !ZgOrphan(true, false, false, false, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
