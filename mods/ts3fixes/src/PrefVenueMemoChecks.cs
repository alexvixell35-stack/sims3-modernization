using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;

namespace Ts3Fixes
{
    // prefvenuememo harness check (docs/3021). Read-only: no preferred venue changes.
    public static partial class Fixes
    {
        // PrefVenueMemoCheck run: for every live Sim, the memo's per-venue answers against EA's own
        //   Sim.HasReasonToGoToVenue(IMetaObject) for every public meta object; a difference adds to mismatches 31774.
        //   result  one line "prefvenuememo result (switch on|off): would 31770=, fixed 31771=, errors 31772=, reused 31773=,
        //           mismatches 31774=" (also to ts3native.log for the queue's logRequire)
        public static object PrefVenueMemoCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("prefvenuememo");
            string counters = "would 31770=" + c[kPvmWould] + ", fixed 31771=" + c[kPvmFixed] + ", errors 31772=" + c[kPvmErrors]
                + ", reused 31773=" + c[kPvmHits] + ", mismatches 31774=" + c[kPvmMismatch];
            if (what == "result")
            {
                string line = "prefvenuememo result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "prefvenuememo <run|result>";
            if (sPvmByTuning == null) return "prefvenuememo check: not patched (switch off at load)";
            int sims = 0, answers = 0, diff = 0, reused = 0;
            List<IMetaObject> venues = PvmVenues();
            foreach (Sim s in LotManager.Actors)
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                int hits;
                List<bool> mine = PvmAnswers(s, venues, out hits);
                reused += hits;
                sims++;
                for (int i = 0; i < venues.Count; i++)
                {
                    answers++;
                    if (mine[i] != (bool)sPvmByVenue.Invoke(s, new object[] { venues[i] })) diff++;
                }
            }
            c[kPvmMismatch] += diff;
            string verdict = diff > 0 ? "MISMATCH" : answers == 0 ? "NOBUG" : "SAME";
            return "prefvenuememo compared (switch " + (on ? "on" : "off") + "): " + sims + " Sims x " + venues.Count + " venues, " + answers + " answers, "
                + diff + " differ from EA's, " + reused + " tuning answers reused; comparison: " + verdict + "; " + counters;
        }
    }
}
