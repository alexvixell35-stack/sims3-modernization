using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of ArcadeEffectsFix.cs (docs/12321). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows of that switch; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ArcadefxCheck(string what)
        {
            return ArxCheck("arcadefx", what, kArxArcade, ArxEffect(CocktailTableArcadeMachine.ScreenState.Win) == 1 && ArxEffect(CocktailTableArcadeMachine.ScreenState.Lose) == -1
                && ArxEffect(CocktailTableArcadeMachine.ScreenState.Title) == 0 && ArxEffect(CocktailTableArcadeMachine.ScreenState.Playing) == 0);
        }

        public static object GumballexactCheck(string what)
        {
            return ArxCheck("gumballexact", what, kArxGumball, ArxExact(100, 100) && !ArxExact(99, 100) && !ArxExact(101, 100) && ArxPays(100, 100) && ArxPays(101, 100) && !ArxPays(99, 100));
        }

        public static object MummybearnameCheck(string what)
        {
            return ArxCheck("mummybearname", what, kArxBear, ArxNameKey(1) == kArxMale + "1" && ArxNameKey(2) == kArxFemale + "2");
        }

        public static object NanitescreenCheck(string what)
        {
            return ArxCheck("nanitescreen", what, kArxScreen, ArxLeftOn(true, false, true) && !ArxLeftOn(false, false, true) && !ArxLeftOn(true, true, true) && !ArxLeftOn(true, false, false));
        }

        public static object ArcadeseatCheck(string what)
        {
            return ArxCheck("arcadeseat", what, kArxSeat, !ArxSecondSeat(Slot.ContainmentSlot_0) && ArxSecondSeat(Slot.ContainmentSlot_1) && !ArxSecondSeat(Slot.None));
        }

        static object ArxCheck(string sw, string what, int would, bool rows)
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
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
