using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;

namespace Ts3Fixes
{
    // spmergelot harness check (docs/4004). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        static string MlcifState() { return sMlcifSwapped ? "swapped" : MlcifSimler() ? "left to simler90" : "not swapped"; }

        // SpMergeLotCheck run: rows for the rule, plus a live count of NPC household pairs EA may merge that the fix refuses.
        //   result  one line "spmergelot result (switch on|off): would 37640=, fixed 37641=, errors 37642=" (also to ts3native.log)
        public static object SpMergeLotCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 37640=" + c[kMlcifWould] + ", fixed 37641=" + c[kMlcifFixed] + ", errors 37642=" + c[kMlcifErrors];
            if (what == "result")
            {
                string line = "spmergelot result (switch " + (ShortcutOn("spmergelot") ? "on" : "off") + "): " + counters + "; IsValid " + MlcifState();
                DiagLine(line);
                return line;
            }
            if (what != "run") return "spmergelot <run|result>";
            bool on = ShortcutOn("spmergelot");
            bool rows = MlcifRefuse(true, false, false) && !MlcifRefuse(true, true, false) && !MlcifRefuse(true, false, true) && !MlcifRefuse(false, false, false);
            int pairs = 0, refused = 0;
            foreach (Household a in Household.sHouseholdList)
            {
                if (a == null || a.IsSpecialHousehold || a.IsActive || a.LotHome == null) continue;
                foreach (Household b in Household.sHouseholdList)
                {
                    if (b == null || b == a || b.IsSpecialHousehold || b.IsActive || !a.CanMergeWithHousehold(b, true)) continue;
                    pairs++;
                    int n = a.NumActorMembersCountingPregnancy + b.NumActorMembersCountingPregnancy;
                    if (MlcifRefuse(true, a.LotHome.CanSupportPopulation(n), MlcifPartners(a, b))) refused++;
                }
            }
            string verdict = !rows || sMlcifType == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "spmergelot check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", IsValid " + MlcifState() + "; live: " + pairs
                + " NPC household pairs EA may merge, " + refused + " the fix refuses (kept home too small); verdict: " + verdict + "; " + counters;
        }
    }
}
