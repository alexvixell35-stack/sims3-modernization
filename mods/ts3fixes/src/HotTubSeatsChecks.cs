using Sims3.Gameplay.Objects.Plumbing;

namespace Ts3Fixes
{
    // hottubseats harness check (docs/2157). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HotTubSeatsCheck run: rows of the three rules ((a) free seats first only for an autonomous arrival with some but not all
        //   seats free and unclaimed; (b) refuse only an autonomous true when seated + arriving >= seats; (c) keep the seat only for
        //   an NPC's autonomous GetIn, a free seat, a household Sim on a player order); live: hot tubs, seated Sims, arrivals.
        //   result  one line "hottubseats result (switch on|off): plan would 28680=, plan free 28681=, plan ea 28682=, test would 28683=,
        //           test refused 28684=, seat would 28685=, seat kept 28686=, errors 28687=" (also to ts3native.log for logRequire)
        public static object HotTubSeatsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("hottubseats");
            string counters = "plan would 28680=" + c[kHtsPlanWould] + ", plan free 28681=" + c[kHtsPlanFree] + ", plan ea 28682=" + c[kHtsPlanEa]
                + ", test would 28683=" + c[kHtsTestWould] + ", test refused 28684=" + c[kHtsTestRefused] + ", seat would 28685=" + c[kHtsSeatWould]
                + ", seat kept 28686=" + c[kHtsSeatKept] + ", errors 28687=" + c[kHtsErrors];
            if (what == "result")
            {
                string line = "hottubseats result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "hottubseats <run|result>";
            bool rows = HtsPlanCase(true, true, 1, 4) == 2 && HtsPlanCase(false, true, 1, 4) == 1 && HtsPlanCase(true, false, 1, 4) == 0
                && HtsPlanCase(true, true, 0, 4) == 0 && HtsPlanCase(true, true, 4, 4) == 0
                && HtsTestRefuse(true, true, 3, 1, 4) && !HtsTestRefuse(true, true, 3, 0, 4) && !HtsTestRefuse(true, true, 2, 1, 4)
                && !HtsTestRefuse(true, false, 3, 1, 4) && !HtsTestRefuse(false, true, 3, 1, 4)
                && HtsKeepSeat(true, true, true, true, true) && !HtsKeepSeat(false, true, true, true, true) && !HtsKeepSeat(true, false, true, true, true)
                && !HtsKeepSeat(true, true, false, true, true) && !HtsKeepSeat(true, true, true, false, true) && !HtsKeepSeat(true, true, true, true, false);
            int tubs = 0, seated = 0;
            foreach (HotTubBase t in Sims3.Gameplay.Queries.GetObjects<HotTubBase>())
            {
                if (t == null || t.HasBeenDestroyed) continue;
                tubs++;
                seated += t.UseCount;
            }
            bool members = sHtsPick != null && sHtsWorked != null;
            string verdict = !rows || !members ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "hottubseats check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", members=" + members + "; live: " + tubs + " hot tubs, "
                + seated + " Sims using them, " + sHtsArrivals.Count + " arrivals tracked; verdict: " + verdict + "; hottubseats: " + counters;
        }
    }
}
