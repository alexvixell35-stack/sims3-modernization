using System.Collections.Generic;
using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // snubend harness check (docs/2109). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SnubEndCheck run: the pure rules (a snub is over at EA's kSnubDurationHours; a list entry is live only with a
        //   relationship and an own start time inside that span), then the Sims in the world whose list holds an entry that is
        //   not a running snub of their own (or a doubled entry) right now.
        //   result  one line "snubend result (switch on|off): would 28405=, fixed 28400=, ..., errors 28406=" (also to ts3native.log)
        public static object SnubEndCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "snubend result (switch " + (ShortcutOn("snubend") ? "on" : "off") + "): would 28405=" + c[kSneWould]
                    + ", fixed 28400=" + c[kSneTimeout] + ", fixed stop 28401=" + c[kSneStop] + ", fixed expiry 28402=" + c[kSneExpiry]
                    + ", fixed ageup 28403=" + c[kSneAgeUp] + ", fixed startup 28404=" + c[kSneStartup] + ", errors 28406=" + c[kSneErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "snubend <run|result>";
            bool on = ShortcutOn("snubend");
            long d = SneDuration();
            bool rows = d > 0 && !SneExpired(0, 5 * d, d) && !SneExpired(100, 99 + d, d) && SneExpired(100, 100 + d, d)
                && SneLive(true, 100, 99 + d, d) && !SneLive(true, 100, 100 + d, d) && !SneLive(true, 0, 50, d) && !SneLive(false, 100, 101, d);
            int sims = 0, withList = 0, bad = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed) continue;
                sims++;
                if (s.mSnubManager == null || s.mSnubManager.ListOfSnubTargets == null) continue;
                withList++;
                bool doubled;
                List<ulong> stale = SneStale(s, out doubled);
                if (stale != null || doubled) bad++;
            }
            string verdict = !rows ? "UNEXPECTED" : bad > 0 ? "BROKEN" : "FIXED";
            return "snubend check (switch " + (on ? "on" : "off") + ", kSnubDurationHours " + Sims3.Gameplay.ChildAndTeenUpdates.SnubManager.kSnubDurationHours
                + "): rows=" + rows + "; live: " + sims + " Sims, " + withList + " with a snub list, " + bad + " with an entry that is not a running snub of their own; verdict: "
                + verdict + "; would 28405=" + c[kSneWould] + ", errors 28406=" + c[kSneErrors];
        }
    }
}
