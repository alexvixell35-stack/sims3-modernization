using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;

namespace Ts3Fixes
{
    // hoopfatigued harness check (docs/2137). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HoopFatiguedCheck run: the rule rows (a rested partner stays; a fatigued one stays with the switch off and goes
        //   with it on) and, live, how many human Sims in the world have the Fatigued moodlet right now.
        //   result  one line "hoopfatigued result (switch on|off): would 28604=, fixed 28605=, errors 28606=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object HoopFatiguedCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("hoopfatigued");
            string counters = "would 28604=" + c[kHfgWould] + ", fixed 28605=" + c[kHfgFixed] + ", errors 28606=" + c[kHfgErrors];
            if (what == "result")
            {
                string line = "hoopfatigued result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "hoopfatigued <run|result>";
            bool rows = HfgKeep(false, true) && HfgKeep(false, false) && HfgKeep(true, false) && !HfgKeep(true, true);
            int sims = 0, fatigued = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || !s.SimDescription.IsHuman || s.BuffManager == null) continue;
                sims++;
                if (s.BuffManager.HasElement(BuffNames.Fatigued)) fatigued++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "hoopfatigued check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sims + " human Sims, " + fatigued
                + " with Fatigued; verdict: " + verdict + "; " + counters;
        }
    }
}
