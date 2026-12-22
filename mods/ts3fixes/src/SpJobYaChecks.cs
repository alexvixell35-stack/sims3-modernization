using Sims3.Gameplay;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // spjobya harness check (docs/4001). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SpJobYaCheck run: rows (key kinds, the age set off and on against the stages EA's Adult_Employment counts) and a
        //   live count of NPC young adults the Adult keys can now pick (unemployed, employed).
        //   result  one line "spjobya result (switch on|off): would 37610=, fixed 37611=, errors 37612=, young adults picked 37613="
        //           (also to ts3native.log for the queue's logRequire)
        public static object SpJobYaCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 37610=" + c[kSjWould] + ", fixed 37611=" + c[kSjFixed] + ", errors 37612=" + c[kSjErrors] + ", young adults picked 37613=" + c[kSjYa];
            if (what == "result")
            {
                string line = "spjobya result (switch " + (ShortcutOn("spjobya") ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "spjobya <run|result>";
            bool on = ShortcutOn("spjobya");
            CASAgeGenderFlags demo = CASAgeGenderFlags.YoungAdult | CASAgeGenderFlags.Adult; // AdultEmploymentRate's stages
            bool rows = SjKind("Get Job (Adult)") == 0 && SjKind("Quit Job (Adult)") == 1 && SjKind("Get Fired (Adult)") == 2
                && SjKind("Get Job (Teen)") < 0 && SjKind("Quit Job (Elder)") < 0 && SjKind("Retire (Elder)") < 0
                && SjAge(true) == demo && (SjAge(false) & CASAgeGenderFlags.YoungAdult) == 0 && (SjAge(true) & CASAgeGenderFlags.YoungAdult) != 0
                && (SjAge(true) & (CASAgeGenderFlags.Teen | CASAgeGenderFlags.Elder)) == 0;
            int jobless = 0, employed = 0;
            foreach (Household h in Household.sHouseholdList)
            {
                if (h == null || h.IsSpecialHousehold || h.IsActive || h == GameStates.TravelHousehold) continue;
                foreach (SimDescription sd in h.SimDescriptions)
                {
                    if (sd == null || !sd.YoungAdult || sd.IsServicePerson || sd.CareerManager == null) continue;
                    if (sd.CareerManager.Occupation == null) jobless++;
                    else if (sd.CareerManager.OccupationAsCareer != null) employed++;
                }
            }
            string verdict = !rows || sSjMissing.Length > 0 || SjMissing().Length > 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "spjobya check (switch " + (on ? "on" : "off") + "): rows=" + rows + (SjMissing().Length > 0 ? ", missing " + SjMissing() : "") + "; live: NPC young adults "
                + jobless + " unemployed, " + employed + " in a career; verdict: " + verdict + "; " + counters;
        }
    }
}
