using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // celeblimoworld harness check (docs/2740). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CelebLimoWorldCheck run: the rule rows (NPC path and ordinary worlds are EA's; a limo request is held back only
        //   inside an armed call with the switch on; the taxi is built only when a limo was held back and EA returned
        //   nothing) and the live state (this world's car rule).
        //   result  one line "celeblimoworld result (switch on|off): would 29901=<n>, fixed 29900=<n>, seen 29903=<n>,
        //           errors 29902=<n>", also to ts3native.log
        public static object CelebLimoWorldCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("celeblimoworld");
            if (what == "result")
            {
                string line = "celeblimoworld result (switch " + (on ? "on" : "off") + "): would 29901=" + c[kLmwWould] + ", fixed 29900=" + c[kLmwFixed]
                    + ", seen 29903=" + c[kLmwSeen] + ", errors 29902=" + c[kLmwErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "celeblimoworld <run|result>";
            bool rows = !LmwApplies(true, true) && !LmwApplies(false, false) && !LmwApplies(true, false) && LmwApplies(false, true)
                && LmwLimoAnswer(false, true, true) == 0 && LmwLimoAnswer(true, false, true) == 0 && LmwLimoAnswer(true, true, false) == 1 && LmwLimoAnswer(true, true, true) == 2
                && !LmwNeedsTaxi(0, false) && !LmwNeedsTaxi(1, true) && LmwNeedsTaxi(1, false) && LmwNeedsTaxi(2, false);
            bool special = Vehicle.WorldHasSpecialCarRules(GameUtils.GetCurrentWorld());
            string verdict = !rows || sLmwArmed ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "celeblimoworld check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: world " + GameUtils.GetCurrentWorld() + ", special car rules " + special + ", armed " + sLmwArmed
                + "; verdict: " + verdict + "; fixed 29900=" + c[kLmwFixed] + ", would 29901=" + c[kLmwWould] + ", errors 29902=" + c[kLmwErrors] + ", seen 29903=" + c[kLmwSeen];
        }
    }
}
