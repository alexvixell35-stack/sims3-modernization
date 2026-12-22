namespace Ts3Fixes
{
    // Harness checks of ScienceFixes.cs (docs/8502). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object HelpercolorCheck(string what) { return SciCheck("helpercolor", what, kSciColor); }
        public static object BoardpresentCheck(string what) { return SciCheck("boardpresent", what, kSciBoard); }
        public static object StudyitembackCheck(string what) { return SciCheck("studyitemback", what, kSciBack); }
        public static object MelderphoneCheck(string what) { return SciCheck("melderphone", what, kSciPhone); }
        public static object TestsubjectgoneCheck(string what) { return SciCheck("testsubjectgone", what, kSciWait); }
        public static object SamplestationCheck(string what) { return SciCheck("samplestation", what, kSciStation); }
        public static object SamplenobodyCheck(string what) { return SciCheck("samplenobody", what, kSciNobody); }
        public static object StudytestfastCheck(string what) { return SciCheck("studytestfast", what, kSciFast); }

        // would / fixed / errors are three slots in a row
        static object SciCheck(string sw, string what, int would)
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
            bool rows = SciHelper(false, 2) && !SciHelper(true, 2) && !SciHelper(false, 0) && SciStale(true, false, false) && !SciStale(true, true, false) && !SciStale(true, false, true) && !SciStale(false, false, false)
                && SciPick(new bool[] { true, false }, new bool[] { false, false }) == 1 && SciPick(new bool[] { false, false }, new bool[] { true, false }) == 1 && SciPick(new bool[] { false, true }, new bool[] { true, false }) == 0
                && SciPick(new bool[] { true }, new bool[] { false }) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
