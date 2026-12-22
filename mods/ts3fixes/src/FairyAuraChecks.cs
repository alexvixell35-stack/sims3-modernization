using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // Harness checks of FairyAura.cs (docs/6504). Read-only.
    public static partial class Fixes
    {
        public static object AuraFreeWillCheck(string what) { return AfwCheck("aurafreewill", what, kAfwWould); }
        public static object SootheLevelCheck(string what) { return AfwCheck("soothelevel", what, kSthWould); }
        public static object WingColorSeedCheck(string what) { return AfwCheck("wingcolorseed", what, kWcsWould); }
        public static object FairyMenuTestCheck(string what) { return AfwCheck("fairymenutest", what, kFmtWould); }

        // would / fixed / errors are three slots in a row
        static object AfwCheck(string sw, string what, int would)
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
            bool rows = AfwLevel(AutonomyLevel.One) == AutonomyLevel.OffForSelectableSims && AfwLevel(AutonomyLevel.OffForAllSims) == AutonomyLevel.OffForAllSims
                && AfwLevel(AutonomyLevel.OffForSelectableSims) == AutonomyLevel.OffForSelectableSims && FmtSkip(false, false) && FmtSkip(true, false) && !FmtSkip(true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
