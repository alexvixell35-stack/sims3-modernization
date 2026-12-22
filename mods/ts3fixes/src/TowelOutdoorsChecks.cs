namespace Ts3Fixes
{
    // toweloutdoors harness check (docs/2160). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TowelOutdoorsCheck run: the autonomous towel offer refuses EA's true only when EA's player test refuses the Sim's spot
        //   for a placement reason. Rows: autonomous + bad spot -> refused; good spot -> EA's true; player order -> EA's answer;
        //   EA's false stays false; switch off -> EA's answer; only GenericFail / Gen_BadTerrainType count as placement codes.
        //   result  one line "toweloutdoors result (switch on|off): would 28697=<n>, fixed 28696=<n>, kept 28699=<n>, errors 28698=<n>",
        //           also to ts3native.log
        public static object TowelOutdoorsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("toweloutdoors");
            if (what == "result")
            {
                string line = "toweloutdoors result (switch " + (on ? "on" : "off") + "): would 28697=" + c[kToWould]
                    + ", fixed 28696=" + c[kToRefused] + ", kept 28699=" + c[kToKept] + ", errors 28698=" + c[kToErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "toweloutdoors <run|result>";
            bool rows = ToRefuse(true, true, true, true) && !ToRefuse(true, true, false, true) && !ToRefuse(true, false, true, true)
                && !ToRefuse(false, true, true, true) && !ToRefuse(true, true, true, false)
                && ToPlacementCode(Sims3.Gameplay.Interactions.InteractionTestResult.GenericFail)
                && ToPlacementCode(Sims3.Gameplay.Interactions.InteractionTestResult.Gen_BadTerrainType)
                && !ToPlacementCode(Sims3.Gameplay.Interactions.InteractionTestResult.Pass)
                && !ToPlacementCode(Sims3.Gameplay.Interactions.InteractionTestResult.Tuning_DisallowUserDirected);
            string verdict = !rows ? "UNEXPECTED" : sToDef == null ? "NOT FOUND" : on ? "FIXED" : "BROKEN";
            return "toweloutdoors check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict
                + "; refused 28696=" + c[kToRefused] + ", would 28697=" + c[kToWould] + ", kept 28699=" + c[kToKept] + ", errors 28698=" + c[kToErrors];
        }
    }
}
