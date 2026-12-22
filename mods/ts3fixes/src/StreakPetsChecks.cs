using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // streakpets harness check (docs/2131). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // StreakPetsCheck run: the rule rows (no kid -> EA's radius; human kid -> EA's radius; animals only -> EA's radius
        //   with the switch off, none with it on) and, live, how many Sims in the world would be refused right now only
        //   because of a baby animal in EA's radius.
        //   result  one line "streakpets result (switch on|off): would 28600=, fixed 28601=, errors 28602=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object StreakPetsCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("streakpets");
            if (what == "result")
            {
                string line = "streakpets result (switch " + (on ? "on" : "off") + "): would 28600=" + c[kSkpWould] + ", fixed 28601=" + c[kSkpFixed]
                    + ", errors 28602=" + c[kSkpErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "streakpets <run|result>";
            bool rows = SkpCase(false, false) == 0 && SkpCase(true, false) == 1 && SkpCase(true, true) == 1 && SkpCase(false, true) == 2
                && SkpRadius(0, true, 30f) == 30f && SkpRadius(1, true, 30f) == 30f && SkpRadius(2, false, 30f) == 30f && SkpRadius(2, true, 30f) == kSkpNoRadius;
            float ea = sSkpRadius != null && !sSkpShrunk ? (float)sSkpRadius.GetValue(null) : sSkpEaRadius;
            int sims = 0, animalOnly = 0;
            if (ea > 0f)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.SimDescription == null || !s.SimDescription.IsHuman || s.SimDescription.TeenOrBelow) continue;
                    sims++;
                    if (SkpScan(s.Position, ea) == 2) animalOnly++;
                }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "streakpets check (switch " + (on ? "on" : "off") + ", EA radius " + ea + "): rows=" + rows + "; live: " + sims
                + " grown human Sims, " + animalOnly + " with only baby animals in the radius; verdict: " + verdict
                + "; would 28600=" + c[kSkpWould] + ", fixed 28601=" + c[kSkpFixed] + ", errors 28602=" + c[kSkpErrors];
        }
    }
}
