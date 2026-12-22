namespace Ts3Fixes
{
    // Harness checks of FairyForms.cs (docs/6502). Read-only.
    public static partial class Fixes
    {
        public static object TrueFormBindCheck(string what) { return TfbCheck("trueformbind", what, kTfbWould); }
        public static object UniformHelperCheck(string what) { return TfbCheck("uniformhelper", what, kUnhWould); }

        // would / fixed / errors are three slots in a row
        static object TfbCheck(string sw, string what, int would)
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
            bool rows = TfbStale(true, false, false) && !TfbStale(false, false, false) && !TfbStale(true, true, true) && TfbStale(true, true, false)
                && UnhLeft(true, false, true) && !UnhLeft(true, true, true) && !UnhLeft(true, false, false) && !UnhLeft(false, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
