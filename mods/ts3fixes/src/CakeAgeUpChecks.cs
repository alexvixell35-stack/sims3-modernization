using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.CookingObjects;

namespace Ts3Fixes
{
    // cakeageup harness check (docs/2547). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CakeAgeUpCheck run: rows for the pure decision (free only an unserved cake of this Sim, with no age-up pending or
        //   done, switch on), the Cake members found, and the live count of cakes that wait for a birthday Sim and are not
        //   served (a stuck cake shows here while its Sim is not aging).
        //   result  one line, also written to ts3native.log: cakeageup result (switch on|off): would 14220=n, fixed 13470=n,
        //           errors 13472=n, aborted 13471=n (13470 refused and 13471 aborted are both "fixed")
        public static object CakeAgeUpCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("cakeageup");
            string counters = "would 14220=" + c[kCauWould] + ", fixed 13470=" + c[kCauRefused] + ", errors 13472=" + c[kCauErrors]
                + ", aborted 13471=" + c[kCauAborted];
            if (what == "result")
            {
                string line = "cakeageup result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "cakeageup <run|result>";
            bool rows = CauFree(true, true, false, false) && !CauFree(false, true, false, false) && !CauFree(true, false, false, false)
                && !CauFree(true, true, true, false) && !CauFree(true, true, false, true);
            bool members = sCauBday != null && sCauServed != null;
            int cakes = 0, waiting = 0;
            if (members)
                foreach (Cake cake in Sims3.Gameplay.Queries.GetObjects<Cake>())
                {
                    if (cake == null || cake.HasBeenDestroyed) continue;
                    cakes++;
                    if (sCauBday.GetValue(cake) is Sim && !(bool)sCauServed.GetValue(cake)) waiting++;
                }
            string verdict = !rows || !members ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "cakeageup check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", members=" + members + "; live: " + cakes
                + " cakes, " + waiting + " unserved with a birthday Sim set; verdict: " + verdict + "; cakeageup: " + counters;
        }
    }
}
