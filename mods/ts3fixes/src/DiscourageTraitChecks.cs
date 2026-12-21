using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // discouragetrait harness check (docs/2480). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // DiscourageTraitCheck run: EA's kDiscourageTraitScore is added once, only on the output side, only with a conflict
        //   and the switch on. Rows: conflict -> EA's score + penalty; no conflict, input side or switch off -> EA's score;
        //   raised trait commodity -> candidate; lowered one or a motive -> not.
        //   live: Sims in the world for whom an output raising TraitNeat conflicts with their own traits right now (Slob Sims).
        //   result  counters 13110-13112
        public static object DiscourageTraitCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "discouragetrait: added npc 13110=" + c[13110] + ", added hh 13111=" + c[13111] + ", errors 13112=" + c[13112];
            if (what == "result") return counters;
            if (what != "run") return "discouragetrait <run|result>";
            bool on = ShortcutOn("discouragetrait");
            float p = InteractionScorer.kDiscourageTraitScore;
            bool rows = DtsScore(10f, true, true, true, p) == 10f + p && DtsScore(10f, true, false, true, p) == 10f
                && DtsScore(10f, false, true, true, p) == 10f && DtsScore(10f, true, true, false, p) == 10f
                && DtsCandidate(CommodityKind.TraitNeat, 1f) && !DtsCandidate(CommodityKind.TraitNeat, -1f) && !DtsCandidate(CommodityKind.Hunger, 1f);
            List<CommodityChange> neat = new List<CommodityChange>();
            neat.Add(new CommodityChange(CommodityKind.TraitNeat, 1f));
            int sims = 0, conflict = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.TraitManager == null) continue;
                sims++;
                if (DtsConflict(s, neat)) conflict++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "discouragetrait check (switch " + (on ? "on" : "off") + ", kDiscourageTraitScore " + p + "): rows=" + rows + "; live: " + sims
                + " Sims, " + conflict + " for whom a Neat output conflicts; verdict: " + verdict + "; " + counters;
        }
    }
}
