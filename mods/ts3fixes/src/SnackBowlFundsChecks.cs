using Sims3.Gameplay.Objects.Counters;
using Sims3.Gameplay.Objects.Miscellaneous;

namespace Ts3Fixes
{
    // snackbowlfunds harness check (docs/2141). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SnackBowlFundsCheck run: the rule rows (EA's no stays; enough funds stay offered; short funds stay offered with
        //   the switch off and are refused with it on; funds equal to the cost are enough) and, live, the professional bars
        //   in the world.
        //   result  one line "snackbowlfunds result (switch on|off): would 28612=, fixed 28613=, errors 28614=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object SnackBowlFundsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("snackbowlfunds");
            string counters = "would 28612=" + c[kSbfWould] + ", fixed 28613=" + c[kSbfFixed] + ", errors 28614=" + c[kSbfErrors];
            if (what == "result")
            {
                string line = "snackbowlfunds result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "snackbowlfunds <run|result>";
            int cost = SnackBowl.kRefillEmptyCost;
            bool rows = !SbfOffer(false, 0, cost, true) && SbfOffer(true, cost, cost, true) && SbfOffer(true, cost + 1, cost, false)
                && SbfOffer(true, cost - 1, cost, false) && !SbfOffer(true, cost - 1, cost, true);
            int bars = Sims3.Gameplay.Queries.GetObjects<BarAdvanced>().Length;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "snackbowlfunds check (switch " + (on ? "on" : "off") + ", bowl cost " + cost + "): rows=" + rows + "; live: " + bars
                + " professional bars; verdict: " + verdict + "; " + counters;
        }
    }
}
