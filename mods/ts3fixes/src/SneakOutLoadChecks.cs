using Sims3.Gameplay.Actors;
using Sims3.Gameplay.EventSystem;

namespace Ts3Fixes
{
    // sneakoutload harness check (docs/2180). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SneakOutLoadCheck run: the rule rows (a saved listener the tracker does not hold is registered again; none
        //   saved, completed or already registered is left alone) and, live, how many Punishment listeners are dead now.
        //   result  one line "sneakoutload result (switch on|off): would 29381=, fixed 29380=, errors 29382="
        //           (also to ts3native.log for the queue's logRequire)
        public static object SneakOutLoadCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("sneakoutload");
            if (what == "result")
            {
                string line = "sneakoutload result (switch " + (on ? "on" : "off") + "): would 29381=" + c[kSolWould] + ", fixed 29380=" + c[kSolFixed]
                    + ", errors 29382=" + c[kSolErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "sneakoutload <run|result>";
            bool rows = LrNeedsReadd(true, false, false) && !LrNeedsReadd(false, false, false) && !LrNeedsReadd(true, true, false)
                && !LrNeedsReadd(true, false, true);
            bool fields = sSoFrom != null && sSoOn != null && sSolMissedWork != null;
            int sims = 0, dead = 0;
            if (fields)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.Punishment == null) continue;
                    sims++;
                    EventListener[] l = SolSaved(s.Punishment);
                    if (LrStale(l[0])) dead++;
                    if (LrStale(l[1])) dead++;
                    if (sims == 1 && LrStale(l[2])) dead++;   // the static one, once
                }
            string verdict = !rows || !fields ? "UNEXPECTED" : dead > 0 ? "BROKEN" : on ? "FIXED" : "NOBUG";
            return "sneakoutload check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", fields=" + fields + "; live: " + sims
                + " Sims with a punishment record, " + dead + " dead listeners; verdict: " + verdict
                + "; registered again 29380=" + c[kSolFixed] + ", would 29381=" + c[kSolWould] + ", errors 29382=" + c[kSolErrors];
        }
    }
}
