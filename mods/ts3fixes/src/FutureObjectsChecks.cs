namespace Ts3Fixes
{
    // Harness checks of FutureObjects.cs (docs/8405). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object HologroupgenreCheck(string what) { return FwoCheck("hologroupgenre", what, kFwoGenre); }
        public static object HologrouppriceCheck(string what) { return FwoCheck("hologroupprice", what, kFwoPrice); }
        public static object SynthprogramdoneCheck(string what) { return FwoCheck("synthprogramdone", what, kFwoProgram); }
        public static object SynthautonewCheck(string what) { return FwoCheck("synthautonew", what, kFwoNew); }
        public static object FutureupgradecarryCheck(string what) { return FwoCheck("futureupgradecarry", what, kFwoCarry); }
        public static object SonicjetresetCheck(string what) { return FwoCheck("sonicjetreset", what, kFwoJets); }
        public static object CleanupbaseCheck(string what) { return FwoCheck("cleanupbase", what, kFwoBase); }
        public static object AlmanacqueststepsCheck(string what) { return FwoCheck("almanacqueststeps", what, kFwoQuest); }

        // would / fixed / errors are three slots in a row
        static object FwoCheck(string sw, string what, int would)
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
            bool rows = FwoPack(new bool[] { true, false, true }) == 5 && FwoKnows(5, 0) && !FwoKnows(5, 1) && FwoKnows(5, 2)
                && FwoOpen(false, 3, 3) && !FwoOpen(true, 3, 3) && !FwoOpen(false, 2, 3)
                && FwoOther(new int[] { 50, 0 }, 50) && !FwoOther(new int[] { 50, 50 }, 50);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
