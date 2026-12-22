namespace Ts3Fixes
{
    // Harness checks of StoryAndSleep.cs (docs/11303). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CribstorytestCheck(string what) { return StsCheck("cribstorytest", what, kStsCrib); }
        public static object GhoststorylightsCheck(string what) { return StsCheck("ghoststorylights", what, kStsLamp); }
        public static object BagownerCheck(string what) { return StsCheck("bagowner", what, kStsBag); }
        public static object SeesawcalloverCheck(string what) { return StsCheck("seesawcallover", what, kStsSaw); }

        // would / fixed / errors are three slots in a row
        static object StsCheck(string sw, string what, int would)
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
            bool rows = StsRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
