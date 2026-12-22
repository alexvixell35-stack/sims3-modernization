namespace Ts3Fixes
{
    // Harness checks of ResortCare.cs (docs/9800). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ResortweddingpairCheck(string what) { return ZcaCheck("resortweddingpair", what, kZcaWed); }
        public static object ResortcrewgapsCheck(string what) { return ZcaCheck("resortcrewgaps", what, kZcaCrew); }
        public static object ResortcrewnoticeCheck(string what) { return ZcaCheck("resortcrewnotice", what, kZcaTell); }
        public static object ResortratingviewCheck(string what) { return ZcaCheck("resortratingview", what, kZcaView); }
        public static object ResortbubblefreshCheck(string what) { return ZcaCheck("resortbubblefresh", what, kZcaBubble); }

        // would / fixed / errors are three slots in a row
        static object ZcaCheck(string sw, string what, int would)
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
            bool rows = ZcaPair(true, true, true) && !ZcaPair(true, true, false) && !ZcaPair(true, false, false) && ZcaPair(false, false, false) && !ZcaPair(false, true, true)
                && ZcaNext(100f, 500f, 50f, -68f) == 150f && ZcaNext(100f, 120f, 50f, -68f) == 120f && ZcaNext(100f, 0f, 50f, -68f) == 32f
                && ZcaLooks(20f, 20f, 5f) == 1 && ZcaLooks(0f, 20f, 5f) == -1 && ZcaLooks(10f, 20f, 5f) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
