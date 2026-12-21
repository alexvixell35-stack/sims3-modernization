namespace Ts3Fixes
{
    // fountainclean harness check (docs/2325). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // FountainCleanCheck run: when CleanOut.Run ends and the fountain still says it is being cleaned (reset or exception
        //   during the clean), the flag is cleared (NPC: fountainclean, household: fountaincleanhh).
        //   Controls: flag already cleared, or another Sim is cleaning the fountain -> left alone (EA's code).
        //   off BROKEN = flag kept, the fountain can never be cleaned again; on FIXED = cleared.
        //   live: chocolate fountains and how many say they are being cleaned now.
        //   result  counters 12640-12644
        public static object FountainCleanCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "fountainclean: cleared 12640=" + c[12640] + ", cleared hh 12641=" + c[12641] + ", hh left to EA 12642=" + c[12642]
                + ", other cleaner 12643=" + c[12643] + ", errors 12644=" + c[12644];
            if (what == "result") return counters;
            if (what != "run") return "fountainclean <run|result>";
            bool on = ShortcutOn("fountainclean"), onHh = ShortcutOn("fountaincleanhh");
            bool npc = FclDecide(on, onHh, false, true, false) == 1;
            bool hh = FclDecide(on, onHh, true, true, false) == 1;
            bool control = FclDecide(on, onHh, false, false, false) != 0 || FclDecide(on, onHh, true, false, false) != 0
                || FclDecide(on, onHh, false, true, true) == 1 || FclDecide(on, onHh, true, true, true) == 1;
            int fountains = 0, flagged = 0;
            if (sFclBeing != null)
                foreach (Sims3.Store.Objects.ChocolateFountain t in Sims3.Gameplay.Queries.GetObjects<Sims3.Store.Objects.ChocolateFountain>())
                {
                    if (t == null) continue;
                    fountains++;
                    if ((bool)sFclBeing.GetValue(t)) flagged++;
                }
            bool fixedAll = npc == on && hh == onHh;
            string verdict = control ? "UNEXPECTED" : !on && !onHh ? (npc || hh ? "UNEXPECTED" : "BROKEN") : (fixedAll ? "FIXED" : "UNEXPECTED");
            return "fountainclean check (switch " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + "): stale flag cleared npc=" + npc + " household=" + hh
                + ", controls=" + control + "; live: fountains " + fountains + ", flagged now " + flagged + "; verdict: " + verdict + "; " + counters;
        }
    }
}
