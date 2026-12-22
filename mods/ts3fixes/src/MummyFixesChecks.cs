namespace Ts3Fixes
{
    // Harness checks of MummyFixes.cs (docs/7601). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SarcWooHooBabyCheck(string what) { return WmuCheck("sarcwoohoobaby", what, kWmuBaby); }
        public static object CursedVisibleTraitCheck(string what) { return WmuCheck("cursedvisibletrait", what, kWmuTrait); }
        public static object PleadSoundCheck(string what) { return WmuCheck("pleadsound", what, kWmuSound); }
        public static object CurseStageTimeCheck(string what) { return WmuCheck("cursestagetime", what, kWmuStage); }
        public static object MummyLosesAwayCheck(string what) { return WmuCheck("mummylosesaway", what, kWmuLost); }

        // would / fixed / errors are three slots in a row
        static object WmuCheck(string sw, string what, int would)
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
            bool rows = WmuUntilStage(0, 16080f, 15840, 10080, 4320) == 240f && WmuUntilStage(1, 10080f, 15840, 10080, 4320) == 0f && WmuUntilStage(2, 4560f, 15840, 10080, 4320) == 240f && WmuUntilStage(3, 9000f, 15840, 10080, 4320) == 0f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
