namespace Ts3Fixes
{
    // Harness checks of TransformSwap.cs (docs/6101). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FeralCancelCheck(string what) { return TlsCheck("feralcancel", what, kFcnWould); }
        public static object TransformLateSwapCheck(string what) { return TlsCheck("transformlateswap", what, kTlsWould); }
        public static object MoodLampWaitCheck(string what) { return TlsCheck("moodlampwait", what, kMlwWould); }

        // would / fixed / errors are three slots in a row
        static object TlsCheck(string sw, string what, int would)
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
            bool rows = TlsLate(true, true, true) && TlsLate(false, false, true) && !TlsLate(true, false, true) && !TlsLate(true, true, false) && !TlsLate(false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
