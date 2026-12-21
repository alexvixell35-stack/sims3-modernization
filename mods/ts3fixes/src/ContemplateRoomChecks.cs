namespace Ts3Fixes
{
    // contemplateroom harness check (docs/2430). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ContemplateRoomCheck run: the autonomous Contemplate test refuses EA's true only when none of Run's candidates is in
        //   the Sim's room. Rows: autonomous, no candidate in the room -> refused; one candidate -> EA's true; player order -> EA's
        //   answer; EA's false stays false; switch off -> EA's answer.
        //   live: Genius Sims in the world for whom EA's autonomous test passes with no candidate in their room right now.
        //   result  one line "contemplateroom result (switch on|off): would 12962=<n>, fixed 12960=<n>, fixed hh 12961=<n>, errors 12963=<n>", also to ts3native.log
        public static object ContemplateRoomCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "contemplateroom: refused npc 12960=" + c[12960] + ", refused hh 12961=" + c[12961] + ", seen off 12962=" + c[12962] + ", errors 12963=" + c[12963];
            if (what == "result")
            {
                string line = "contemplateroom result (switch " + (ShortcutOn("contemplateroom") ? "on" : "off") + "): would 12962=" + c[12962]
                    + ", fixed 12960=" + c[12960] + ", fixed hh 12961=" + c[12961] + ", errors 12963=" + c[12963];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "contemplateroom <run|result>";
            bool on = ShortcutOn("contemplateroom"), hh = ShortcutOn("contemplateroomhh");
            bool rows = CtrRefuse(true, true, 0, true) && !CtrRefuse(true, true, 1, true) && !CtrRefuse(true, false, 0, true)
                && !CtrRefuse(false, true, 0, true) && !CtrRefuse(true, true, 0, false);
            int genius = 0, none = 0;
            if (sCtrDef != null)
            {
                foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.TraitManager == null || !s.TraitManager.HasElement(Sims3.Gameplay.ActorSystems.TraitNames.Genius)) continue;
                    genius++;
                    if (CtrSameRoom(s) == 0) none++;
                }
            }
            string verdict = !rows ? "UNEXPECTED" : sCtrDef == null ? "NOT FOUND" : on ? "FIXED" : "BROKEN";
            return "contemplateroom check (switch " + (on ? "on" : "off") + ", hh " + (hh ? "on" : "off") + "): rows=" + rows + "; live: " + genius
                + " Genius Sims, " + none + " with no contemplate candidate in their room; verdict: " + verdict + "; " + counters;
        }
    }
}
