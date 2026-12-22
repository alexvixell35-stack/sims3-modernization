namespace Ts3Fixes
{
    // Harness checks of SpecialOutfits.cs (docs/7001). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MermaidAgeDownTailCheck(string what) { return SoCheck("mermaidagedowntail", what, kSoTail); }
        public static object MermaidTailFreshCheck(string what) { return SoCheck("mermaidtailfresh", what, kSoFresh); }
        public static object DiveOutfitFreshCheck(string what) { return SoCheck("diveoutfitfresh", what, kSoDive); }
        public static object MermaidColorCapCheck(string what) { return SoCheck("mermaidcolorcap", what, kSoCap); }

        // would / fixed / errors are three slots in a row
        static object SoCheck(string sw, string what, int would)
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
            bool rows = SoFree(false, false) && !SoFree(true, false) && !SoFree(false, true) && SoKeys().Length > 12;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
