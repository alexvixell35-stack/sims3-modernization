using Sims3.Gameplay.Objects.Insect;

namespace Ts3Fixes
{
    // beeattackstale harness check (docs/2345). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BeeAttackStaleCheck run: a beekeeping box whose stored attack target was destroyed or disposed is released before
        //   Feed / Clean / Harvest / Smoke Out test and before the box's reset (NPC: beeattackstale, household:
        //   beeattackstalehh). Controls: no target, or a live attack -> left to EA's alarm.
        //   off BROKEN = target kept, box refused; on FIXED = released.
        //   live: boxes, how many hold a target now and how many of those are stale.
        //   result  counters 12700-12704
        public static object BeeAttackStaleCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "beeattackstale: cleared 12700=" + c[12700] + ", cleared hh 12701=" + c[12701] + ", hh left to EA 12702=" + c[12702]
                + ", seen off 12703=" + c[12703] + ", errors 12704=" + c[12704];
            if (what == "result") return counters;
            if (what != "run") return "beeattackstale <run|result>";
            bool on = ShortcutOn("beeattackstale"), onHh = ShortcutOn("beeattackstalehh");
            bool npc = BasDecide(on, onHh, false, true) == 1;
            bool hh = BasDecide(on, onHh, true, true) == 1;
            bool control = BasDecide(on, onHh, false, false) != 0 || BasDecide(on, onHh, true, false) != 0 || BasStale(null);
            int boxes = 0, held = 0, stale = 0;
            if (sBasTarget != null)
                foreach (BeekeepingBox b in Sims3.Gameplay.Queries.GetObjects<BeekeepingBox>())
                {
                    if (b == null) continue;
                    boxes++;
                    Sims3.Gameplay.Actors.Sim s = sBasTarget.GetValue(b) as Sims3.Gameplay.Actors.Sim;
                    if (s == null) continue;
                    held++;
                    if (BasStale(s)) stale++;
                }
            bool fixedAll = npc == on && hh == onHh;
            string verdict = control ? "UNEXPECTED" : !on && !onHh ? (npc || hh ? "UNEXPECTED" : "BROKEN") : (fixedAll ? "FIXED" : "UNEXPECTED");
            return "beeattackstale check (switch " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + "): stale target released npc=" + npc + " household=" + hh
                + ", controls=" + control + "; live: boxes " + boxes + " (" + held + " holding a target, " + stale + " stale); verdict: " + verdict + "; " + counters;
        }
    }
}
