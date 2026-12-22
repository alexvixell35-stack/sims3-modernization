using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;

namespace Ts3Fixes
{
    // spcareerskill harness check (docs/4006). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        static string CzState() { return sCzSwapped ? "swapped" : CzSimler() ? "left to simler90" : "not swapped"; }

        // SpCareerSkillCheck run: rows for the fit share, plus a live count of careers that measure a skill.
        //   result  one line "spcareerskill result (switch on|off): would 37660=, fixed 37661=, errors 37662=" (also to ts3native.log)
        public static object SpCareerSkillCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 37660=" + c[kCzWould] + ", fixed 37661=" + c[kCzFixed] + ", errors 37662=" + c[kCzErrors];
            if (what == "result")
            {
                string line = "spcareerskill result (switch " + (ShortcutOn("spcareerskill") ? "on" : "off") + "): " + counters + "; ChooseRandomCareer " + CzState();
                DiagLine(line);
                return line;
            }
            if (what != "run") return "spcareerskill <run|result>";
            bool on = ShortcutOn("spcareerskill");
            bool rows = CzShare(-1, 10) == 0f && CzShare(0, 10) == 0f && CzShare(5, 10) == 0.5f && CzShare(10, 10) == 1f && CzShare(3, 0) == 0f;
            int careers = 0, measured = 0;
            foreach (Career k in CareerManager.CareerList)
            {
                if (k == null) continue;
                careers++;
                if (CzCareerSkills(k).Count > 0) measured++;
            }
            string verdict = !rows || sCzChoice == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "spcareerskill check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", ChooseRandomCareer " + CzState() + "; live: " + careers
                + " careers, " + measured + " measure a skill; verdict: " + verdict + "; " + counters;
        }
    }
}
