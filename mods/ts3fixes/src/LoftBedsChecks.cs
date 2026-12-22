namespace Ts3Fixes
{
    // Harness checks of LoftBeds.cs (docs/8703). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LoftbedgoneCheck(string what) { return LfbCheck("loftbedgone", what, kLfbGone); }
        public static object LoftbedslotcheckCheck(string what) { return LfbCheck("loftbedslotcheck", what, kLfbSlot); }

        // would / fixed / errors are three slots in a row
        static object LfbCheck(string sw, string what, int would)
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
            bool rows = LfbMix(LfbMix(0UL, 1UL, 1f, 0f, 2f, 0f, 1f), 2UL, 3f, 0f, 2f, 0f, 1f) == LfbMix(LfbMix(0UL, 2UL, 3f, 0f, 2f, 0f, 1f), 1UL, 1f, 0f, 2f, 0f, 1f)
                && LfbMix(0UL, 1UL, 1f, 0f, 2f, 0f, 1f) != LfbMix(0UL, 1UL, 1.01f, 0f, 2f, 0f, 1f) && LfbMix(0UL, 1UL, 1f, 0f, 2f, 0f, 1f) != LfbMix(0UL, 1UL, 1f, 0f, 2f, 1f, 0f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
