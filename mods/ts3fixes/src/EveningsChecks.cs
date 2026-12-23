using Sims3.Gameplay.Interactions;

namespace Ts3Fixes
{
    // Harness checks of Evenings.cs (docs/12272). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SelfemployedwashCheck(string what) { return EvngCheck("selfemployedwash", what, kEvngWash); }
        public static object BathwaitingCheck(string what) { return EvngCheck("bathwaiting", what, kEvngBath); }

        // would / fixed / errors are three slots in a row
        static object EvngCheck(string sw, string what, int would)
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
            bool rows = EvngNoStart(-1f) && EvngNoStart(24f) && !EvngNoStart(0f) && !EvngNoStart(8f) && !EvngNoStart(21f)
                && EvngEnds(true, true, true) && !EvngEnds(false, true, true) && !EvngEnds(true, false, true) && !EvngEnds(true, true, false)
                && EvngCounts(false, InteractionPriorityLevel.UserDirected) && EvngCounts(false, InteractionPriorityLevel.High)
                && !EvngCounts(true, InteractionPriorityLevel.UserDirected) && !EvngCounts(false, InteractionPriorityLevel.NonCriticalNPCBehavior);
            return (rows ? "PASS " : "FAIL ") + sw + " rows";
        }
    }
}
