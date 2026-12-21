using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // wagonprepare harness check (docs/2502). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // WagonPrepareCheck run: a Welcome Wagon in Prepare exits when no visit is pending, or when Prepare has lasted EA's
        //   kMaximumWaitTime. Rows: none pending -> all failed; pending past the time -> timeout; pending before it -> EA;
        //   not in Prepare or switch off -> EA.
        //   live: Welcome Wagon situations now, how many in Prepare, how many of those with no visit pending, and how many
        //   Sims in the world have meta-autonomy off as a wagoner of such a stuck Prepare.
        //   result  one line "wagonprepare result (switch on|off): would 14030=, would timeout 14031=, fixed 13200=, ..." (also to ts3native.log)
        public static object WagonPrepareCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "wagonprepare: all failed 13200=" + c[13200] + ", timed out 13201=" + c[13201] + ", from save 13202=" + c[13202]
                + ", polls 13203=" + c[13203] + ", errors 13204=" + c[13204];
            if (what == "result")
            {
                string line = "wagonprepare result (switch " + (ShortcutOn("wagonprepare") ? "on" : "off") + "): would 14030=" + c[14030]
                    + ", would timeout 14031=" + c[14031] + ", fixed 13200=" + c[13200] + ", fixed timeout 13201=" + c[13201]
                    + ", errors 13204=" + c[13204] + ", from save 13202=" + c[13202] + ", polls 13203=" + c[13203];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "wagonprepare <run|result>";
            bool on = ShortcutOn("wagonprepare");
            float max = WwpMaxWait();
            bool rows = WwpExit(true, 0, 0f, max, true) == 1 && WwpExit(true, 2, max, max, true) == 2 && WwpExit(true, 2, max - 0.1f, max, true) == 0
                && WwpExit(false, 0, max, max, true) == 0 && WwpExit(true, 0, max, max, false) == 0;
            int all = 0, prepare = 0, stuck = 0, metaOff = 0;
            foreach (Situation x in Situation.sAllSituations.ToArray())
            {
                WelcomeWagonSituation w = x as WelcomeWagonSituation;
                if (w == null || w.SituationExited) continue;
                all++;
                if (sWwpPrepare == null || w.Child == null || w.Child.GetType() != sWwpPrepare) continue;
                prepare++;
                if (WwpPending(w) > 0) continue;
                stuck++;
                foreach (Sim s in w.Wagon) if (s != null && s.Autonomy != null && !s.Autonomy.AllowedToRunMetaAutonomy) metaOff++;
            }
            string found = sWwpPrepare == null ? " (WelcomeWagonSituation+Prepare NOT FOUND)" : sWwpMaxWait == null ? " (kMaximumWaitTime NOT FOUND, 2 h used)" : "";
            string verdict = !rows ? "UNEXPECTED" : sWwpPrepare == null ? "NOT FOUND" : on ? "FIXED" : "BROKEN";
            return "wagonprepare check (switch " + (on ? "on" : "off") + ", kMaximumWaitTime " + max + " h)" + found + ": rows=" + rows + "; live: " + all
                + " Welcome Wagons, " + prepare + " in Prepare, " + stuck + " with no visit pending, " + metaOff + " wagoners with meta-autonomy off; verdict: "
                + verdict + "; " + counters;
        }
    }
}
