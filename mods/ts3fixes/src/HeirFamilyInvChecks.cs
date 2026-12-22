using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // heirfamilyinv harness check (docs/2183). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HeirFamilyInvCheck run: the decision rows (the family inventory takes over only with items, no EA heir, another
        //   living member and a family inventory), and live: Sims of the active household for whom EA would find no heir now.
        //   result  one line "heirfamilyinv result (switch on|off): would 28816=, fixed 28817=, items 28818=, errors 28819="
        //           (also to ts3native.log for the queue's logRequire)
        public static object HeirFamilyInvCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("heirfamilyinv");
            string counters = "would 28816=" + c[kHfiWould] + ", fixed 28817=" + c[kHfiFixed] + ", items 28818=" + c[kHfiItems] + ", errors 28819=" + c[kHfiErrors];
            if (what == "result")
            {
                string line = "heirfamilyinv result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "heirfamilyinv <run|result>";
            bool rows = HfiTakesOver(false, false, true, true) && !HfiTakesOver(true, false, true, true) && !HfiTakesOver(false, true, true, true)
                && !HfiTakesOver(false, false, false, true) && !HfiTakesOver(false, false, true, false);
            int sims = 0, noHeir = 0, cases = 0;
            Household h = Household.ActiveHousehold;
            if (h != null)
                foreach (Sim s in h.Sims)
                {
                    if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                    sims++;
                    if (!HfiEaHeir(s)) noHeir++;
                    if (HfiCase(s)) cases++;
                }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "heirfamilyinv check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sims + " household Sims, " + noHeir
                + " with no heir in the world, " + cases + " whose items would be lost now; verdict: " + verdict + "; " + counters;
        }
    }
}
