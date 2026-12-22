namespace Ts3Fixes
{
    // Harness checks of ProsperityTree.cs (docs/6804). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TreeAoeLeaveCheck(string what) { return PtrCheck("treeaoeleave", what, kPtrLeave); }
        public static object TreeAoeRateCheck(string what) { return PtrCheck("treeaoerate", what, kPtrRate); }

        // would / fixed / errors are three slots in a row
        static object PtrCheck(string sw, string what, int would)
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
            bool rows = PtrStep(-1f) == kPtrSleepHours && PtrStep(0.004f) == 0.004f && PtrStep(0.02f) == 0.02f && PtrStep(9f) == kPtrSleepHours;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
