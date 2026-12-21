using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    // repairdone harness check (docs/2500). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // RepairDoneCheck run: the repairman leaves Fixing early only when EA still sees a broken object and none of the
        //   broken objects passes EA's own repair filters. Rows: nothing fixable -> early; one fixable -> EA; EA found nothing
        //   -> EA (already leaving); switch off -> EA. Reason rows: out of world / not for the handyman / not serviceable / no
        //   route / fixable.
        //   live: repairmen in Fixing now, and how many of them EA keeps although nothing broken on the lot is theirs.
        //   result  one line "repairdone result (switch on|off): would 14010=, fixed 13180=, errors 13184=, ..." (also to ts3native.log)
        public static object RepairDoneCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "repairdone: ended early 13180=" + c[13180] + ", not handyman 13181=" + c[13181] + ", not serviceable 13182=" + c[13182]
                + ", no route 13183=" + c[13183] + ", errors 13184=" + c[13184];
            if (what == "result")
            {
                string line = "repairdone result (switch " + (ShortcutOn("repairdone") ? "on" : "off") + "): would 14010=" + c[14010]
                    + ", fixed 13180=" + c[13180] + ", errors 13184=" + c[13184] + ", not handyman 13181=" + c[13181]
                    + ", not serviceable 13182=" + c[13182] + ", no route 13183=" + c[13183];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "repairdone <run|result>";
            bool on = ShortcutOn("repairdone");
            bool rows = RpdDone(true, 0, true) && !RpdDone(true, 1, true) && !RpdDone(false, 0, true) && !RpdDone(true, 0, false)
                && RpdWhy(false, true, true, true) == 2 && RpdWhy(true, false, true, true) == 1 && RpdWhy(true, true, false, true) == 2
                && RpdWhy(true, true, true, false) == 3 && RpdWhy(true, true, true, true) == 0;
            int fixing = 0, stuck = 0;
            foreach (Situation s in Situation.sAllSituations.ToArray())
            {
                RepairmanSituation p = s as RepairmanSituation;
                if (p == null || p.SituationExited || !(p.Child is RepairmanSituation.Fixing) || p.Worker == null || p.Lot == null) continue;
                fixing++;
                if (p.Lot.FindBrokenObject() != null && RpdFixable(p.Lot, p.Worker, null) == 0) stuck++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "repairdone check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + fixing + " repairmen fixing, " + stuck
                + " kept by objects they cannot fix; verdict: " + verdict + "; " + counters;
        }
    }
}
