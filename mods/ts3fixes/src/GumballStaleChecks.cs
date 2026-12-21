namespace Ts3Fixes
{
    // gumballstale harness check (docs/2390). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // GumballStaleCheck run: a gumball machine whose stored user was destroyed or disposed, or whose repeat alarm died with
        //   a reset Sim, is released before EA's ValidateForGumballSickness (NPC: gumballstale, household: gumballstalehh).
        //   Controls: no user, or a live user with a pending alarm -> left to EA.
        //   off BROKEN = state kept; on FIXED = released.
        //   live: machines, how many hold a user now and how many of those are stale.
        //   result  counters 12840-12844
        public static object GumballStaleCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "gumballstale: released 12840=" + c[12840] + ", released hh 12841=" + c[12841] + ", hh left to EA 12842=" + c[12842]
                + ", seen off 12843=" + c[12843] + ", errors 12844=" + c[12844];
            if (what == "result") return counters;
            if (what != "run") return "gumballstale <run|result>";
            bool on = ShortcutOn("gumballstale"), onHh = ShortcutOn("gumballstalehh");
            bool npc = GbsDecide(on, onHh, false, true) == 1;
            bool hh = GbsDecide(on, onHh, true, true) == 1;
            bool control = GbsDecide(on, onHh, false, false) != 0 || GbsDecide(on, onHh, true, false) != 0
                || GbsStale(null, false, false) || GbsStale(null, true, true) || !GbsStale(null, true, false);
            int machines = 0, held = 0, stale = 0;
            if (sGbsUser != null && sGbsAlarm != null)
                foreach (Sims3.Store.Objects.GumballMachine m in Sims3.Gameplay.Queries.GetObjects<Sims3.Store.Objects.GumballMachine>())
                {
                    if (m == null) continue;
                    machines++;
                    Sims3.Gameplay.Actors.Sim s = sGbsUser.GetValue(m) as Sims3.Gameplay.Actors.Sim;
                    Sims3.Gameplay.Utilities.AlarmHandle h = (Sims3.Gameplay.Utilities.AlarmHandle)sGbsAlarm.GetValue(m);
                    bool set = h != Sims3.Gameplay.Utilities.AlarmHandle.kInvalidHandle;
                    if (s == null && !set) continue;
                    held++;
                    bool pending = set && Sims3.Gameplay.Utilities.AlarmManager.Global.GetTimeLeft(h, Sims3.Gameplay.Utilities.TimeUnit.Minutes) > 0f;
                    if (GbsStale(s, set, pending)) stale++;
                }
            bool fixedAll = npc == on && hh == onHh;
            string verdict = control ? "UNEXPECTED" : !on && !onHh ? (npc || hh ? "UNEXPECTED" : "BROKEN") : (fixedAll ? "FIXED" : "UNEXPECTED");
            return "gumballstale check (switch " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + "): stale state released npc=" + npc + " household=" + hh
                + ", controls=" + control + "; live: machines " + machines + " (" + held + " holding a user, " + stale + " stale); verdict: " + verdict + "; " + counters;
        }
    }
}
