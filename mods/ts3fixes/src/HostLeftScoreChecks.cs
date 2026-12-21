using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // hostleftscore harness check (docs/2542). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HostLeftScoreCheck run: rows for the guest copy (nulls dropped, duplicates once, empty list empty), then a live
        //   census of running parties: Guests still listed (the Sims EA's AllHostsHaveLeft would send home unscored) and
        //   the HouseParty guest count scored so far. Force test: throw a party, wait for Happening with guests on the lot,
        //   move every host off the lot, wait one pulse, read `result` and PartyFixCheck outcome.
        //   result  counters 13420-13422, 14170 (would); also written to ts3native.log
        public static object HostLeftScoreCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "hostleftscore: house 13420=" + c[13420] + ", npc 13421=" + c[13421] + ", errors 13422=" + c[13422];
            if (what == "result")
            {
                // one log line for the queue (DiagLine adds "ts3fixes: "); would/fixed/errors first, fixed = HouseParty guests scored, npc = NpcParty guests scored
                string line = "hostleftscore result (switch " + (ShortcutOn("hostleftscore") ? "on" : "off") + "): would 14170=" + c[14170]
                    + ", fixed 13420=" + c[13420] + ", errors 13422=" + c[13422] + ", npc 13421=" + c[13421];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "hostleftscore <run|result>";
            bool on = ShortcutOn("hostleftscore");
            List<Sim> nulls = new List<Sim>();
            nulls.Add(null);
            bool rows = HlsToScore(null).Count == 0 && HlsToScore(new List<Sim>()).Count == 0 && HlsToScore(nulls).Count == 0;
            int parties = 0, listed = 0, scored = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.Autonomy == null || s.Autonomy.SituationComponent == null) continue;
                foreach (Sims3.Gameplay.Autonomy.Situation sit in s.Autonomy.SituationComponent.Situations)
                {
                    Party p = sit as Party;
                    if (p == null || p.Host != s) continue;
                    parties++;
                    listed += p.Guests.Count;
                    HouseParty hp = p as HouseParty;
                    if (hp != null && sPfGuests != null) scored += (int)sPfGuests.GetValue(hp);
                }
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "hostleftscore check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + parties + " parties, "
                + listed + " guests listed, " + scored + " HouseParty guests scored; verdict: " + verdict + "; " + counters;
        }
    }
}
