using System.Collections;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;

namespace Ts3Fixes
{
    // takenaging harness check (docs/2514). Read-only.
    public static partial class Fixes
    {
        // TakenAgingCheck run: rows for the give-back rule; live: SimDescriptions in the world that have AgingEnabled and an
        //   AgingState but are not in AgingManager.AgingStates (frozen; children taken by the social worker and their pets
        //   end up here without the fix, other causes possible), and how many of those are children or pets.
        //   result  one line (also written to ts3native.log): would 14280, fixed 13280, errors 13282, visits 13281
        public static object TakenAgingCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "takenaging: given back 13280=" + c[13280] + ", visits 13281=" + c[13281] + ", errors 13282=" + c[13282];
            if (what == "result")
            {
                string line = "takenaging result (switch " + (ShortcutOn("takenaging") ? "on" : "off") + "): would 14280=" + c[14280]
                    + ", fixed 13280=" + c[13280] + ", errors 13282=" + c[13282] + ", visits 13281=" + c[13281];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "takenaging <run|result>";
            bool on = ShortcutOn("takenaging");
            bool rows = TaShouldAdd(true, false, true, true) && !TaShouldAdd(false, false, true, true) && !TaShouldAdd(true, true, true, true)
                && !TaShouldAdd(true, false, false, true) && !TaShouldAdd(true, false, true, false);
            AgingManager am = AgingManager.Singleton;
            IList states = am != null && sTaStates != null ? sTaStates.GetValue(am) as IList : null;
            int frozen = 0, young = 0;
            if (states != null)
                foreach (Household h in Household.sHouseholdList)
                {
                    if (h == null) continue;
                    foreach (SimDescription d in h.AllSimDescriptions)
                    {
                        if (d == null || !TaShouldAdd(d.IsValidDescription, d.IsDead, d.AgingEnabled, d.AgingState != null) || states.Contains(d.AgingState)) continue;
                        frozen++;
                        if (d.ChildOrBelow || d.IsPet) young++;
                    }
                }
            string verdict = !rows ? "UNEXPECTED" : states == null ? "NO AGINGMANAGER" : young > 0 ? "FROZEN SIMS PRESENT" : on ? "FIXED" : "OK";
            return "takenaging check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + frozen + " aging-enabled Sims not in AgingManager, "
                + young + " of them children or pets; verdict: " + verdict + "; " + counters;
        }
    }
}
