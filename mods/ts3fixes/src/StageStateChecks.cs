namespace Ts3Fixes
{
    // Harness checks of StageState.cs (docs/8604). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object StageabortCheck(string what) { return StgCheck("stageabort", what, kStgAbort); }
        public static object DjshowmusicCheck(string what) { return StgCheck("djshowmusic", what, kStgMusic); }
        public static object StagelightrandomCheck(string what) { return StgCheck("stagelightrandom", what, kStgLight); }
        public static object StagelayouteditCheck(string what) { return StgCheck("stagelayoutedit", what, kStgEdit); }
        public static object StageindoorrouteCheck(string what) { return StgCheck("stageindoorroute", what, kStgRoute); }
        public static object StagepropsbackCheck(string what) { return StgCheck("stagepropsback", what, kStgBack); }
        public static object HouselightsCheck(string what) { return StgCheck("houselights", what, kStgHouse); }

        // would / fixed / errors are three slots in a row
        static object StgCheck(string sw, string what, int would)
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
            bool rows = StgEntry(true, true, false, true) == kStgKeep && StgEntry(true, false, true, false) == kStgKeep && StgEntry(true, false, true, true) == kStgDrop && StgEntry(true, false, false, false) == kStgDrop
                && StgEntry(false, true, true, false) == kStgDrop && StgEffect(Sims3.Gameplay.Interfaces.ShowEventType.kShowEffect1) && StgEffect(Sims3.Gameplay.Interfaces.ShowEventType.kShowEffectFailure) && !StgEffect(Sims3.Gameplay.Interfaces.ShowEventType.kShowStart)
                && !StgEffect(Sims3.Gameplay.Interfaces.ShowEventType.kShowEnd);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
