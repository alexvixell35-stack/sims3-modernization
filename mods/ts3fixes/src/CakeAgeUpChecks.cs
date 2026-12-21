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
        //   result  counters 13470-13472
        public static object CakeAgeUpCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "cakeageup: refused 13470=" + c[13470] + ", aborted 13471=" + c[13471] + ", errors 13472=" + c[13472];
            if (what == "result") return counters;
            if (what != "run") return "cakeageup <run|result>";
            bool on = ShortcutOn("cakeageup");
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
                + " cakes, " + waiting + " unserved with a birthday Sim set; verdict: " + verdict + "; " + counters;
        }
    }
}
