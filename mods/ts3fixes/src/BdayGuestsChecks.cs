using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // bdayguests harness check (docs/2549). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BdayGuestsCheck run: rows for the pure decision (a guest not yet listed whose IsDueToAgeUp is true, switch on), the
        //   member found, and per running BirthdayParty the guests that are due and missing from BirthdaySims.
        //   result  counters 13478-13479
        public static object BdayGuestsCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "bdayguests: added 13478=" + c[13478] + ", errors 13479=" + c[13479];
            if (what == "result") return counters;
            if (what != "run") return "bdayguests <run|result>";
            bool on = ShortcutOn("bdayguests");
            bool rows = BdgAdd(true, true, false, true) && !BdgAdd(false, true, false, true) && !BdgAdd(true, false, false, true)
                && !BdgAdd(true, true, true, true) && !BdgAdd(true, true, false, false);
            bool members = sBdgList != null;
            int parties = 0, guests = 0, missing = 0;
            if (members)
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    BirthdayParty p = s == null ? null : s.GetSituationOfType<BirthdayParty>();
                    if (p == null || p.Host != s) continue;
                    parties++;
                    foreach (Sim g in p.Guests)
                    {
                        if (g == null || g.SimDescription == null) continue;
                        guests++;
                        if (!g.SimDescription.Elder && !p.BirthdaySims.Contains(g) && g.SimDescription.IsDueToAgeUp()) missing++;  // elders skipped: their test rolls a die
                    }
                }
            string verdict = !rows || !members ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "bdayguests check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", members=" + members + "; live: " + parties
                + " birthday parties, " + guests + " guests, " + missing + " due but not birthday Sims; verdict: " + verdict + "; " + counters;
        }
    }
}
