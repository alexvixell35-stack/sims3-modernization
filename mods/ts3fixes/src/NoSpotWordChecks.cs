using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // Harness checks of NoSpotWord.cs (docs/11704). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object NospotwordCheck(string what) { return NspCheck("nospotword", what, kNspWord); }

        // would / fixed / errors are three slots in a row
        static object NspCheck(string sw, string what, int would)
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
            bool rows = NspOrder(false, InteractionPriorityLevel.UserDirected) && NspOrder(false, InteractionPriorityLevel.High) && !NspOrder(false, InteractionPriorityLevel.Autonomous) && !NspOrder(true, InteractionPriorityLevel.UserDirected) && NspSay(true, false, false, true) && !NspSay(false, false, false, true) && !NspSay(true, true, false, true) && !NspSay(true, false, true, true) && !NspSay(true, false, false, false) && NspListed(typeof(Sims3.Gameplay.Actors.Sim.HorseGraze)) && NspListed(typeof(Sims3.Gameplay.Objects.HobbiesSkills.SoccerBallObject.PlaySoccer)) && !NspListed(typeof(Sims3.Gameplay.Actors.Sim.PlayPretend));
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
