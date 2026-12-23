namespace Ts3Fixes
{
    // Harness checks of MagicHomework.cs (docs/10402). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MagichomeworkCheck(string what) { return MgwCheck("magichomework", what, kMgwDone); }
        public static object MagichomeworkresetCheck(string what) { return MgwCheck("magichomeworkreset", what, kMgwReset); }

        // would / fixed / errors are three slots in a row
        static object MgwCheck(string sw, string what, int would)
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
            bool rows = would == kMgwReset ? MgwLeft(0f, 50f) && MgwLeft(49.9f, 50f) && !MgwLeft(50f, 50f) && !MgwLeft(100f, 50f)
                : MgwSilent(false, true, true) && !MgwSilent(true, true, true) && !MgwSilent(false, true, false) && !MgwSilent(false, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
