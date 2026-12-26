using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // buffloadlisten harness check (docs/2171). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BuffLoadListenCheck run: the rule rows (a saved listener the tracker does not hold is registered again; none
        //   saved, completed or already registered is left alone) and, live, how many Imminent Romance / Imminent Nemesis /
        //   Inner Beauty instances in the world have a dead listener right now.
        //   result  one line "buffloadlisten result (switch on|off): would 29361=, fixed 29360=, errors 29362="
        //           (also to ts3native.log for the queue's logRequire)
        public static object BuffLoadListenCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("buffloadlisten");
            if (what == "result")
            {
                string line = "buffloadlisten result (switch " + (on ? "on" : "off") + "): would 29361=" + c[kBllWould] + ", fixed 29360=" + c[kBllFixed]
                    + ", errors 29362=" + c[kBllErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "buffloadlisten <run|result>";
            bool rows = LrNeedsReadd(true, false, false) && !LrNeedsReadd(false, false, false) && !LrNeedsReadd(true, true, false)
                && !LrNeedsReadd(true, false, true);
            int buffs = 0, dead = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.BuffManager == null) continue;
                foreach (BuffInstance bi in s.BuffManager.List)
                {
                    Sims3.Gameplay.EventSystem.EventListener l = BllSaved(bi);
                    if (l == null) continue;
                    buffs++;
                    if (LrStale(l)) dead++;
                }
            }
            string verdict = !rows ? "UNEXPECTED" : dead > 0 ? "BROKEN" : on ? "FIXED" : "NOBUG";
            return "buffloadlisten check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + buffs
                + " Imminent Romance / Imminent Nemesis / Inner Beauty moodlets, " + dead + " with a dead listener; verdict: " + verdict
                + "; registered again 29360=" + c[kBllFixed] + ", would 29361=" + c[kBllWould] + ", errors 29362=" + c[kBllErrors];
        }
    }
}
