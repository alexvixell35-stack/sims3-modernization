using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of DeadRefsReuse.cs (docs/12578): force = both ways of making the list and the walk, compared and timed (six rounds each); result = the counters.
    public static partial class Fixes
    {
        public static object DeadrefreuseCheck(string what)
        {
            string line = what == "result" ? DruResult() : what == "force" ? DruForce() : "deadrefreuse <force|result>";
            DiagLine(line);
            return line;
        }

        static string DruResult()
        {
            int[] c = PatchCounters();
            return "deadrefreuse result (switch " + (ShortcutOn("deadrefreuse") ? "on" : "off") + "): would " + kDruSlot + "=" + c[kDruSlot] + ", fixed " + (kDruSlot + 1) + "=" + c[kDruSlot + 1] + ", errors " + (kDruSlot + 2) + "=" + c[kDruSlot + 2]
                + ", objects " + c[kDruSlot + 3] + ", kept list grew " + c[kDruSlot + 4] + ", walks without a copy " + c[kDruSlot + 5] + ", kept now " + sDruKeep.Count + ", passes " + c[405] + ", stopped " + c[410];
        }

        // one round as the sweep does it with the switch as it stands: the list, then the walk's own list
        static string DruForce()
        {
            if (TaskAlive(sDeadRefTask)) return "deadrefreuse force: a pass is running; verdict: NOBUG";
            bool on = ShortcutOn("deadrefreuse");
            const int rounds = 6;
            StopWatch sw = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            GameObject[] want = Sims3.Gameplay.Queries.GetObjects<GameObject>();
            float sum = 0f, max = 0f, query = 0f;
            int n = 0, walk = 0;
            bool same = true, copied = false;
            for (int r = 0; r < rounds; r++)
            {
                sw.Restart();
                List<object> l = DruObjects();
                SlicedPass<object> p = DruPass(l);
                float us = sw.GetElapsedTimeFloat();
                sum += us;
                if (us > max) max = us;
                n = l.Count;
                walk = p.Count;
                copied = !ReferenceEquals(l, sDruKeep);
                if (n != want.Length || walk != n) same = false;
                for (int i = 0; same && i < n; i++) if (!ReferenceEquals(l[i], want[i])) same = false;
                sw.Restart();
                Sims3.Gameplay.Queries.GetObjects<GameObject>();
                query += sw.GetElapsedTimeFloat();
            }
            sw.Dispose();
            DruDone();
            bool right = same && n > 1000 && sDruKeep.Count == 0;
            return "deadrefreuse force (switch " + (on ? "on" : "off") + "): " + n + " objects, walked " + walk + ", same objects and order " + same + "; " + (sum / rounds / 1000f).ToString("0.0") + " ms a list (worst " + (max / 1000f).ToString("0.0")
                + "), the search alone " + (query / rounds / 1000f).ToString("0.0") + "; verdict: " + (!right || copied == on ? "NOBUG" : on ? "FIXED" : "BROKEN");
        }
    }
}
