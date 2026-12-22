using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // lovestoswimdraw harness check (docs/2908). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // LovesToSwimDrawCheck run: decision rows of LsdAction and, per row, whether a tuning is there (ours or EA's), whether the template
        //   is there and how many instantiated Sims hold the trait without the motive.
        //   result  one line "lovestoswimdraw result (switch on|off): would 30632=, fixed 30630=, sims 30631=, errors 30633="
        //           (also to ts3native.log for the queue's logRequire)
        public static object LovesToSwimDrawCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("lovestoswimdraw");
            string counters = "would 30632=" + c[kLsdWould] + ", fixed 30630=" + c[kLsdRegistered] + ", sims 30631=" + c[kLsdSims] + ", errors 30633=" + c[kLsdErrors];
            if (what == "result")
            {
                string line = "lovestoswimdraw result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "lovestoswimdraw <run|result>";
            bool rows = LsdAction(true, false, false, true) == 1 && LsdAction(true, false, false, false) == 0 && LsdAction(true, true, false, true) == 0
                && LsdAction(false, true, true, true) == -1 && LsdAction(false, true, false, true) == 0 && LsdAction(false, false, false, true) == 2;
            string live = "";
            foreach (LsdRow r in kLsdRows)
            {
                MotiveTuning t = MotiveTuning.GetTuning(r.Kind);
                int missing = 0;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.TraitManager == null || s.Motives == null) continue;
                    if (s.TraitManager.HasElement(r.Trait) && !s.Motives.HasMotive(r.Kind)) missing++;
                }
                live += (live.Length > 0 ? "; " : "") + r.Kind + ": tuning " + (t == null ? "none" : sLsdOurs.ContainsKey(r.Kind) ? "ours from " + r.Template : "EA's")
                    + ", template " + (MotiveTuning.GetTuning(r.Template) != null) + ", Sims without the motive " + missing;
            }
            return "lovestoswimdraw check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; " + live + "; " + counters;
        }
    }
}
