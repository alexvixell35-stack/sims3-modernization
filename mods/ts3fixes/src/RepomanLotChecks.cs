using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    // repomanlot harness check (docs/2515). Read-only.
    public static partial class Fixes
    {
        // RepomanLotCheck run: rows for the arrival rule; live: repo man situations now and how many are for a household that
        //   no longer lives on their lot.
        //   result  one line (also written to ts3native.log): would 14290, fixed 13290 (+ 13291 other household), errors 13292
        public static object RepomanLotCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "repomanlot: left, household gone 13290=" + c[13290] + ", left, other household 13291=" + c[13291] + ", errors 13292=" + c[13292];
            if (what == "result")
            {
                string line = "repomanlot result (switch " + (ShortcutOn("repomanlot") ? "on" : "off") + "): would 14290=" + c[14290]
                    + ", fixed 13290=" + c[13290] + ", errors 13292=" + c[13292] + ", fixed other household 13291=" + c[13291];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "repomanlot <run|result>";
            bool on = ShortcutOn("repomanlot");
            bool rows = RlqVerdict(false, false) == 1 && RlqVerdict(true, false) == 2 && RlqVerdict(true, true) == 0;
            int all = 0, stale = 0;
            if (sRlqHousehold != null)
                foreach (RepomanSituation r in Situation.GetSituations<RepomanSituation>())
                {
                    if (r == null || r.SituationExited || r.Lot == null) continue;
                    all++;
                    Household now = r.Lot.Household;
                    if (RlqVerdict(now != null, now == sRlqHousehold.GetValue(r) as Household) != 0) stale++;
                }
            string verdict = !rows ? "UNEXPECTED" : stale > 0 ? (on ? "STALE (leaves on arrival)" : "BROKEN") : on ? "FIXED" : "OK";
            return "repomanlot check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + all + " repo man situations, " + stale
                + " for a household that no longer lives there; verdict: " + verdict + "; " + counters;
        }
    }
}
