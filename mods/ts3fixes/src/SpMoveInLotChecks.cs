using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // spmoveinlot harness check (docs/4005). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        static string MiState() { return sMiSwapped ? "swapped" : MiSimler() ? "left to simler90" : "not swapped"; }

        // SpMoveInLotCheck run: rows for the preference, plus a live census of EA's candidate lots for NPC households.
        //   result  one line "spmoveinlot result (switch on|off): would 37650=, fixed 37651=, errors 37652=" (also to ts3native.log)
        public static object SpMoveInLotCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 37650=" + c[kMiWould] + ", fixed 37651=" + c[kMiFixed] + ", errors 37652=" + c[kMiErrors];
            if (what == "result")
            {
                string line = "spmoveinlot result (switch " + (ShortcutOn("spmoveinlot") ? "on" : "off") + "): " + counters + "; factory " + MiState();
                DiagLine(line);
                return line;
            }
            if (what != "run") return "spmoveinlot <run|result>";
            bool on = ShortcutOn("spmoveinlot");
            // (cost, beds): affordable lots first, then fewest beds; nothing affordable: fewest beds of all.
            List<int> a = MiPreferred(new int[] { 90000, 20000, 15000, 30000 }, new int[] { 6, 4, 2, 2 }, 25000);
            List<int> b = MiPreferred(new int[] { 90000, 50000 }, new int[] { 6, 4 }, 100);
            bool rows = a.Count == 1 && a[0] == 2 && b.Count == 1 && b[0] == 1;
            int hhs = 0, cands = 0, preferred = 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsSpecialHousehold || h.IsActive) continue;
                hhs++;
                if (hhs > 10) break;
                List<Lot> l = MiCandidates(h);
                int[] cost = new int[l.Count], beds = new int[l.Count];
                for (int i = 0; i < l.Count; i++) { cost[i] = l[i].Cost; beds[i] = MiBeds(l[i]); }
                cands += l.Count;
                if (l.Count > 0) preferred += MiPreferred(cost, beds, h.FamilyFunds).Count;
            }
            string verdict = !rows || sMiFactory == null || sMiLotId == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "spmoveinlot check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", factory " + MiState() + "; live: " + (hhs > 10 ? 10 : hhs)
                + " NPC households sampled, " + cands + " EA candidate lots in all, " + preferred + " preferred; verdict: " + verdict + "; " + counters;
        }
    }
}
