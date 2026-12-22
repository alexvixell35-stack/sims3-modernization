using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // heckledstuck harness check (docs/2140). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HeckledStuckCheck run: decision rows (Heckled + table read + no reset timer -> stale; a reset of this Sim pending, another
        //   HeckleReset pending, table unreadable or not Heckled -> not) and live: Heckled Sims with no reset timer.
        //   result  one line "heckledstuck result (switch on|off): would 28629=, fixed 28628=, errors 28630="
        //           (also to ts3native.log for the queue's logRequire)
        public static object HeckledStuckCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("heckledstuck");
            string counters = "would 28629=" + c[kHkdWould] + ", fixed 28628=" + c[kHkdFixed] + ", errors 28630=" + c[kHkdErrors];
            if (what == "result")
            {
                string line = "heckledstuck result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "heckledstuck <run|result>";
            bool rows = HkdStale(true, true, false, false) && !HkdStale(true, true, true, false) && !HkdStale(true, true, false, true)
                && !HkdStale(true, false, false, false) && !HkdStale(false, true, false, false) && HkdHeckleDef() != null;
            int sims = 0, heckled = 0, stale = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed) continue;
                sims++;
                if (!s.Heckled) continue;
                heckled++;
                bool known, mine, other;
                HkdScan(s, out known, out mine, out other);
                if (HkdStale(true, known, mine, other)) stale++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "heckledstuck check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sims + " Sims, " + heckled
                + " Heckled, " + stale + " with no reset pending; verdict: " + verdict + "; " + counters;
        }
    }
}
