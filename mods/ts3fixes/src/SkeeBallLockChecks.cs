namespace Ts3Fixes
{
    // skeeballlock harness check (docs/2310). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SkeeBallLockCheck run: when PlaySkeeBall.Run ends and the machine still names the Sim (WaitForTurn failed, reset or
        //   exception before the normal release), the claim is released (NPC: skeeballlock, household: skeeballlockhh).
        //   Control: the claim already released or held by another Sim -> left alone (EA's code).
        //   off BROKEN = claim kept, machine refused to every Sim; on FIXED = released.
        //   live: skee-ball machines and how many are claimed now.
        //   result  counters 12600-12603
        public static object SkeeBallLockCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "skeeballlock: released 12600=" + c[12600] + ", released hh 12601=" + c[12601] + ", hh left to EA 12602=" + c[12602] + ", errors 12603=" + c[12603];
            if (what == "result") return counters;
            if (what != "run") return "skeeballlock <run|result>";
            bool on = ShortcutOn("skeeballlock"), onHh = ShortcutOn("skeeballlockhh");
            bool npc = SblDecide(on, onHh, false, true) == 1;
            bool hh = SblDecide(on, onHh, true, true) == 1;
            bool control = SblDecide(on, onHh, false, false) != 0 || SblDecide(on, onHh, true, false) != 0;
            int machines = 0, claimed = 0;
            foreach (Sims3.Gameplay.Objects.Electronics.SkeeBall t in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Electronics.SkeeBall>())
            {
                if (t == null) continue;
                machines++;
                if (t.SimPlayingSkeeBall != null) claimed++;
            }
            bool fixedAll = npc == on && hh == onHh;
            string verdict = control ? "UNEXPECTED" : !on && !onHh ? (npc || hh ? "UNEXPECTED" : "BROKEN") : (fixedAll ? "FIXED" : "UNEXPECTED");
            return "skeeballlock check (switch " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + "): stale claim released npc=" + npc + " household=" + hh
                + ", controls=" + control + "; live: machines " + machines + ", claimed now " + claimed + "; verdict: " + verdict + "; " + counters;
        }
    }
}
