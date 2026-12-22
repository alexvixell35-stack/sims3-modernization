using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // feastlateguest harness check (docs/2117). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // FeastLateGuestCheck run: the decision rows (a guest arriving after the call: released with the switch on, a would with
        //   it off; before the call or a destroyed guest: EA's result kept), and the feast parties running right now.
        //   result  one line "feastlateguest result (switch on|off): would 27404=, fixed 27405=, fixed hh 27406=, errors 27407="
        //           (also to ts3native.log for the queue's logRequire)
        public static object FeastLateGuestCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("feastlateguest");
            string counters = "would 27404=" + c[kFlgWould] + ", fixed 27405=" + c[kFlgNpc] + ", fixed hh 27406=" + c[kFlgHh] + ", errors 27407=" + c[kFlgErrors];
            if (what == "result")
            {
                string line = "feastlateguest result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "feastlateguest <run|result>";
            bool rows = FlgAction(true, true, true) == 2 && FlgAction(true, true, false) == 1 && FlgAction(false, true, true) == 0
                && FlgAction(false, true, false) == 0 && FlgAction(true, false, true) == 0;
            int parties = 0, eating = 0;
            foreach (Situation s in Situation.sAllSituations)
            {
                FeastParty p = s as FeastParty;
                if (p == null) continue;
                parties++;
                if (sFlgStarted != null && (bool)sFlgStarted.GetValue(p)) eating++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "feastlateguest check (switch " + (on ? "on" : "off") + ", hook " + (sFlgStarted != null ? "in" : "not in") + "): rows=" + rows
                + "; live: " + parties + " feast parties, " + eating + " already eating; verdict: " + verdict + "; " + counters;
        }
    }
}
