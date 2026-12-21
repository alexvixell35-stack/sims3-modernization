using System.Collections.Generic;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // barbrawlexit harness check (docs/2566). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BarBrawlExitCheck run: rows of the move-on rule, the EA members the hook needs, and a live count of brawl situations
        //   whose jig is gone (a leaked brawl). result: counters 14420, 13560-13562 (also written to the log).
        public static object BarBrawlExitCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "barbrawlexit: ended no cop 13560=" + c[13560] + ", ended cop sent off 13561=" + c[13561] + ", errors 13562=" + c[13562];
            if (what == "result")
            {
                string line = "barbrawlexit result (switch " + (ShortcutOn("barbrawlexit") ? "on" : "off") + "): would 14420=" + c[14420]
                    + ", fixed 13560=" + c[13560] + ", errors 13562=" + c[13562] + ", fixed with cop 13561=" + c[13561];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "barbrawlexit <run|result>";
            bool on = ShortcutOn("barbrawlexit");
            bool rows = BbxMoveOn(true, true, true, false, false) && !BbxMoveOn(false, true, true, false, false) && !BbxMoveOn(true, false, true, false, false)
                && !BbxMoveOn(true, true, false, false, false) && !BbxMoveOn(true, true, true, true, false) && !BbxMoveOn(true, true, true, false, true);
            bool found = sBbxSit != null && sBbxMasterDef != null && sBbxLectureCtor != null;
            int brawls = 0, leaked = 0;
            foreach (Situation s in new List<Situation>(Situation.sAllSituations))
            {
                BarBrawlSituation b = s as BarBrawlSituation;
                if (b == null || b.SituationExited) continue;
                brawls++;
                if (b.Jig == null || b.Jig.HasBeenDestroyed) leaked++;
            }
            string verdict = !rows || !found ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "barbrawlexit check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", members found=" + found + "; live: " + brawls + " brawls, "
                + leaked + " with the jig gone; verdict: " + verdict + "; " + counters;
        }
    }
}
