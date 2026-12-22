using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Harness checks of SimBotFixes.cs (docs/7202). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SimBotFullHomeCheck(string what) { return SbCheck("simbotfullhome", what, kSbHome); }
        public static object BestFriendArriveCheck(string what) { return SbCheck("bestfriendarrive", what, kSbFriend); }
        public static object SimBotCureFireCheck(string what) { return SbCheck("simbotcurefire", what, kSbCure); }
        public static object SimBotHumCheck(string what) { return SbCheck("simbothum", what, kSbHum); }
        public static object SimBotWalkWaterCheck(string what) { return SbCheck("simbotwalkwater", what, kSbWater); }
        public static object SimBotGuardsCheck(string what) { return SbCheck("simbotguards", what, kSbGuard); }
        public static object LoveTesterHumanCheck(string what) { return SbCheck("lovetesterhuman", what, kSbLove); }

        // would / fixed / errors are three slots in a row
        static object SbCheck(string sw, string what, int would)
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
            bool rows = SbSea(Sims3.Gameplay.Actors.Sim.WalkStyle.ScubaDive) && !SbSea(Sims3.Gameplay.Actors.Sim.WalkStyle.Wade) && SbWithHuman(OccultTypes.Vampire, OccultTypes.None, OccultTypes.Vampire)
                && SbWithHuman(OccultTypes.None, OccultTypes.Witch, OccultTypes.Witch) && !SbWithHuman(OccultTypes.Vampire, OccultTypes.Fairy, OccultTypes.Vampire);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
