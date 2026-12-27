using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // Harness checks of Moodlets4.cs (docs/12251). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FleawashCheck(string what) { return M4dCheck("fleawash", what, kM4dFlea); }
        public static object SingedtwinCheck(string what) { return M4dCheck("singedtwin", what, kM4dSinged); }
        public static object MagnetroofCheck(string what) { return M4dCheck("magnetroof", what, kM4dRoof); }

        // would / fixed / errors are three slots in a row
        static object M4dCheck(string sw, string what, int would)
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
            bool rows = M4dBack(true, OutfitCategories.Singed) && !M4dBack(true, OutfitCategories.Sleepwear) && !M4dBack(true, OutfitCategories.Special) && !M4dBack(false, OutfitCategories.Singed)
                && M4dRoofed(3, false) && M4dRoofed(0, true) && !M4dRoofed(0, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
