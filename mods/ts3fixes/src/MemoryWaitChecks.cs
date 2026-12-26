namespace Ts3Fixes
{
    // Harness checks of MemoryWait.cs (docs/12538). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MemorywaitflushCheck(string what)
        {
            return MwCheck("memorywaitflush", what, kMwFlush, MwDue(3f, 3f) && MwDue(10f, 3f) && !MwDue(2.9f, 3f) && MwDue(0f, 0f));
        }
        public static object MemoryoncebackCheck(string what)
        {
            return MwCheck("memoryonceback", what, kMwOnce, MwStale(false, true, true, false) && !MwStale(true, true, true, false)
                && !MwStale(false, false, true, false) && !MwStale(false, true, false, false) && !MwStale(false, true, true, true));
        }

        // would / fixed / errors are three slots in a row
        static object MwCheck(string sw, string what, int would, bool rows)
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
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
