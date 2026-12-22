using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // spmergelot harness check (docs/4004). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        static string MlState() { return sMlSwapped ? "swapped" : MlSimler() ? "left to simler90" : "not swapped"; }

        // SpMergeLotCheck run: rows for the rule, plus a live count of NPC household pairs EA may merge that the fix refuses.
        //   result  one line "spmergelot result (switch on|off): would 37640=, fixed 37641=, errors 37642=" (also to ts3native.log)
        public static object SpMergeLotCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 37640=" + c[kMlWould] + ", fixed 37641=" + c[kMlFixed] + ", errors 37642=" + c[kMlErrors];
            if (what == "result")
            {
                string line = "spmergelot result (switch " + (ShortcutOn("spmergelot") ? "on" : "off") + "): " + counters + "; IsValid " + MlState();
                DiagLine(line);
                return line;
            }
            if (what != "run") return "spmergelot <run|result>";
            bool on = ShortcutOn("spmergelot");
            bool rows = MlRefuse(true, false, false) && !MlRefuse(true, true, false) && !MlRefuse(true, false, true) && !MlRefuse(false, false, false);
            int pairs = 0, refused = 0;
            foreach (Household a in Household.sHouseholdList)
            {
                if (a == null || a.IsSpecialHousehold || a.IsActive || a.LotHome == null) continue;
                foreach (Household b in Household.sHouseholdList)
                {
                    if (b == null || b == a || b.IsSpecialHousehold || b.IsActive || !a.CanMergeWithHousehold(b, true)) continue;
                    pairs++;
                    int n = a.NumActorMembersCountingPregnancy + b.NumActorMembersCountingPregnancy;
                    if (MlRefuse(true, a.LotHome.CanSupportPopulation(n), MlPartners(a, b))) refused++;
                }
            }
            string verdict = !rows || sMlType == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "spmergelot check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", IsValid " + MlState() + "; live: " + pairs
                + " NPC household pairs EA may merge, " + refused + " the fix refuses (kept home too small); verdict: " + verdict + "; " + counters;
        }
    }
}
