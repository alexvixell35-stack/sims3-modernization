namespace Ts3Fixes
{
    // Harness checks of CarFixes.cs (docs/9302). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CaridlesoundCheck(string what) { return CarCheck("caridlesound", what, kCarSound); }
        public static object CarprefinventoryCheck(string what) { return CarCheck("carprefinventory", what, kCarPref); }
        public static object CarvisitwithCheck(string what) { return CarCheck("carvisitwith", what, kCarVisit); }
        public static object CarschoolnullCheck(string what) { return CarCheck("carschoolnull", what, kCarSchool); }
        public static object OppworkplacenullCheck(string what) { return CarCheck("oppworkplacenull", what, kCarOpp); }
        public static object EcocarpoolCheck(string what) { return CarCheck("ecocarpool", what, kCarEco); }
        public static object ForcecardistCheck(string what) { return CarCheck("forcecardist", what, kCarDist); }
        public static object SvcleavenowCheck(string what) { return CarCheck("svcleavenow", what, kCarLeave); }
        public static object SvcarrivesmoothCheck(string what) { return CarCheck("svcarrivesmooth", what, kCarArrive); }
        public static object NpcteencabCheck(string what) { return CarCheck("npcteencab", what, kCarCab); }
        public static object LabortripCheck(string what) { return CarCheck("labortrip", what, kCarLabor); }

        // would / fixed / errors are three slots in a row
        static object CarCheck(string sw, string what, int would)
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
            bool rows = CarDriveOn(true, true, true, false, 10f, 20f) && !CarDriveOn(true, true, false, false, 10f, 20f) && !CarDriveOn(true, true, true, true, 10f, 20f) && !CarDriveOn(true, true, true, false, 20f, 20f)
                && !CarDriveOn(false, true, true, false, 10f, 20f) && !CarDriveOn(true, false, true, false, 10f, 20f) && CarStale(5u, false) && !CarStale(5u, true) && !CarStale(0u, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
