using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // kegleftover harness check (docs/2540). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // KegLeftoverCheck run: rows for the once-only rule; live: NPC parties running now, kegger / bonfire ones, and how
        //   many still hold their prop. result: one line, also written to ts3native.log (the queue's logRequire reads it):
        //   would 14150 (early end, OnOver not run, switch off), fixed 13400, errors 13403, then the other counters.
        public static object KegLeftoverCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("kegleftover");
            string counters = "kegleftover: end OnOver 13400=" + c[13400] + ", props removed 13401=" + c[13401] + ", repeats skipped 13402=" + c[13402] + ", errors 13403=" + c[13403]
                + ", would end 14150=" + c[14150] + ", would prop 14151=" + c[14151] + ", would repeat 14152=" + c[14152];
            if (what == "result")
            {
                string line = "kegleftover result (switch " + (on ? "on" : "off") + "): would 14150=" + c[14150] + ", fixed 13400=" + c[13400]
                    + ", errors 13403=" + c[13403] + ", would prop 14151=" + c[14151] + ", would repeat 14152=" + c[14152]
                    + ", props removed 13401=" + c[13401] + ", repeats skipped 13402=" + c[13402];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "kegleftover <run|result>";
            bool rows = KloRunOver(true, false) && !KloRunOver(true, true) && KloRunOver(false, true) && KloRunOver(false, false);
            int parties = 0, props = 0, held = 0;
            NpcParty p = NpcParty.GetScheduledNpcParty();
            if (p != null && !p.SituationExited)
            {
                parties++;
                if (p is NpcJuiceKeggerParty) { props++; if (sKloKeg != null && sKloKeg.GetValue(p) != null) held++; }
                if (p is NpcBonfireParty) { props++; if (sKloFire != null && sKloFire.GetValue(p) != null) held++; }
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "kegleftover check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + parties + " NPC party, " + props
                + " with a prop, " + held + " prop held; marked over " + sKloOver.Count + "; verdict: " + verdict + "; " + counters;
        }
    }
}
