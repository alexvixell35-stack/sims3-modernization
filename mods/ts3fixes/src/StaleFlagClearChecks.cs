namespace Ts3Fixes
{
    // staleflagclear harness check (docs/2326). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // StaleFlagClearCheck run: when the walker Take Out or a sprinkler upgrade/tinker Run that set its busy flag ends with
        //   the flag still set (reset or exception during the walk), the flag is cleared (NPC: staleflagclear, household:
        //   staleflagclearhh). Controls: flag set before Run started (another Sim's) or already released -> left alone.
        //   off BROKEN = flag kept, object refused; on FIXED = cleared.
        //   live: walkers / sprinklers and how many have the flag set now.
        //   result  counters 12645-12650
        public static object StaleFlagClearCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "staleflagclear: walker 12645=" + c[12645] + ", walker hh 12646=" + c[12646] + ", sprinkler 12647=" + c[12647]
                + ", sprinkler hh 12648=" + c[12648] + ", hh left to EA 12649=" + c[12649] + ", errors 12650=" + c[12650];
            if (what == "result") return counters;
            if (what != "run") return "staleflagclear <run|result>";
            bool on = ShortcutOn("staleflagclear"), onHh = ShortcutOn("staleflagclearhh");
            bool npc = SfcDecide(on, onHh, false, true, true) == 1;
            bool hh = SfcDecide(on, onHh, true, true, true) == 1;
            bool control = SfcDecide(on, onHh, false, false, true) != 0 || SfcDecide(on, onHh, true, false, true) != 0
                || SfcDecide(on, onHh, false, true, false) != 0 || SfcDecide(on, onHh, true, true, false) != 0;
            int walkers = 0, walkersSet = 0, sprinklers = 0, sprinklersSet = 0;
            if (sSfcWalker != null)
                foreach (Sims3.Store.Objects.WalkerClassic w in Sims3.Gameplay.Queries.GetObjects<Sims3.Store.Objects.WalkerClassic>())
                {
                    if (w == null) continue;
                    walkers++;
                    if ((bool)sSfcWalker.GetValue(w)) walkersSet++;
                }
            if (sSfcSpr != null)
                foreach (Sims3.Gameplay.Objects.Environment.Sprinkler s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Environment.Sprinkler>())
                {
                    if (s == null) continue;
                    sprinklers++;
                    if ((bool)sSfcSpr.GetValue(s)) sprinklersSet++;
                }
            bool fixedAll = npc == on && hh == onHh;
            string verdict = control ? "UNEXPECTED" : !on && !onHh ? (npc || hh ? "UNEXPECTED" : "BROKEN") : (fixedAll ? "FIXED" : "UNEXPECTED");
            return "staleflagclear check (switch " + (on ? "on" : "off") + ", hh " + (onHh ? "on" : "off") + "): stale flag cleared npc=" + npc + " household=" + hh
                + ", controls=" + control + "; live: walkers " + walkers + " (" + walkersSet + " flagged), sprinklers " + sprinklers + " (" + sprinklersSet + " flagged); verdict: "
                + verdict + "; " + counters;
        }
    }
}
