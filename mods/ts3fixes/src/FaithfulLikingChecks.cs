namespace Ts3Fixes
{
    // Harness checks of FaithfulLiking.cs (docs/8705). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FaithfullikingCheck(string what) { return FthCheck("faithfulliking", what, kFthLike); }

        // would / fixed / errors are three slots in a row
        static object FthCheck(string sw, string what, int would)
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
            bool rows = FthBest(1f, 1.5f, true, true) == 1.5f && FthBest(2f, 1.5f, true, true) == 2f && FthBest(1f, 1.5f, false, true) == 1f && FthBest(1f, 1.5f, true, false) == 1f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
