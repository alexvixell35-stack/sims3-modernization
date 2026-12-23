namespace Ts3Fixes
{
    // Harness checks of CareerOutfitIndex.cs (docs/12215). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CareeroutfitindexCheck(string what) { return CoiCheck("careeroutfitindex", what, kCoiIndex); }
        public static object ChipsbodygoneCheck(string what) { return CoiCheck("chipsbodygone", what, kCoiChips); }
        public static object AuditioncrowdCheck(string what) { return CoiCheck("auditioncrowd", what, kCoiCrowd); }

        // would / fixed / errors are three slots in a row
        static object CoiCheck(string sw, string what, int would)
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
            bool rows = CoiOutside(1, 1, false) && CoiOutside(-1, 1, false) && !CoiOutside(0, 1, false) && !CoiOutside(1, 1, true) && !CoiOutside(1, 0, false) && CoiMissing(true, 0, 0) && !CoiMissing(false, 0, 0) && !CoiMissing(true, 1, 0) && !CoiMissing(true, 0, 1) && CoiReplace(true, 1) && !CoiReplace(false, 1) && !CoiReplace(true, 0) && !CoiReplace(true, -2);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
