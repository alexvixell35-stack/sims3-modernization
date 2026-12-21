using System.Collections.Generic;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    // dancerleave harness check (docs/2565). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // DancerLeaveCheck run: rows of the move-on rule (on, live, current leaf -> yes; off, exited, not the leaf -> no), the
        //   EA members the hooks need, and a live count of hired dancers in Performing. result: counters 14410-14411, 13550-13552
        //   (also written to the log).
        public static object DancerLeaveCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "dancerleave: sent to socializing 13550=" + c[13550] + ", inventory exit with return 13551=" + c[13551] + ", errors 13552=" + c[13552];
            if (what == "result")
            {
                string line = "dancerleave result (switch " + (ShortcutOn("dancerleave") ? "on" : "off") + "): would 14410=" + c[14410]
                    + ", fixed 13550=" + c[13550] + ", errors 13552=" + c[13552] + ", inventory would 14411=" + c[14411]
                    + ", inventory exit 13551=" + c[13551];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "dancerleave <run|result>";
            bool on = ShortcutOn("dancerleave");
            bool rows = DlvMoveOn(true, false, true) && !DlvMoveOn(false, false, true) && !DlvMoveOn(true, true, true) && !DlvMoveOn(true, false, false);
            bool found = sDlvPerf != null && sDlvDanceFinished != null && sDlvStereo != null && sDlvFirst != null;
            int dancers = 0, performing = 0;
            foreach (Situation s in new List<Situation>(Situation.sAllSituations))
            {
                DancerServiceSituation d = s as DancerServiceSituation;
                if (d == null || d.SituationExited) continue;
                dancers++;
                Situation leaf = d.GetLeaf();
                if (leaf != null && leaf.GetType() == sDlvPerf) performing++;
            }
            string verdict = !rows || !found ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "dancerleave check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", members found=" + found + "; live: " + dancers + " dancers, "
                + performing + " in Performing; verdict: " + verdict + "; " + counters;
        }
    }
}
