using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    // burglarstuck harness check (docs/2512).
    public static partial class Fixes
    {
        // BurglarStuckCheck run: rows for the release rule; live: burglar situations now, how many wait for a cop, how many
        //   of those have no police situation on their lot (stuck).
        //   sweep   runs the world-load sweep now (changes the world: stuck burglars leave), then the live line
        //   result  one line (also written to ts3native.log): would 14270, fixed 13260 (+ 13261 load, 13262 leave), errors 13263
        public static object BurglarStuckCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "burglarstuck: released after police 13260=" + c[13260] + ", released at load 13261=" + c[13261]
                + ", leave with burglar gone 13262=" + c[13262] + ", errors 13263=" + c[13263];
            if (what == "result")
            {
                string line = "burglarstuck result (switch " + (ShortcutOn("burglarstuck") ? "on" : "off") + "): would 14270=" + c[14270]
                    + ", fixed 13260=" + c[13260] + ", errors 13263=" + c[13263] + ", fixed at load 13261=" + c[13261] + ", leave with burglar gone 13262=" + c[13262];
                DiagLine(line);
                return line;
            }
            if (what != "run" && what != "sweep") return "burglarstuck <run|sweep|result>";
            bool on = ShortcutOn("burglarstuck");
            int swept = what == "sweep" ? BsSweep() : 0;
            bool rows = BsShouldRelease(true, false, false) && !BsShouldRelease(false, false, false)
                && !BsShouldRelease(true, true, false) && !BsShouldRelease(true, false, true) && !BsWaitState(null);
            int all = 0, waiting = 0, stuck = 0;
            foreach (BurglarSituation b in Situation.GetSituations<BurglarSituation>())
            {
                if (b == null || b.SituationExited) continue;
                all++;
                if (!BsWaitState(b.Child)) continue;
                waiting++;
                if (!BsLotHasLivePolice(b)) stuck++;
            }
            string verdict = !rows ? "UNEXPECTED" : stuck > 0 ? (on ? "STUCK (switch on: run sweep)" : "BROKEN") : on ? "FIXED" : "OK";
            return "burglarstuck check (switch " + (on ? "on" : "off") + "): rows=" + rows + (what == "sweep" ? "; swept " + swept : "")
                + "; live: " + all + " burglar situations, " + waiting + " waiting for a cop, " + stuck + " with no police on the lot; verdict: "
                + verdict + "; " + counters;
        }
    }
}
