namespace Ts3Fixes
{
    // poolswimtired harness check (docs/2167). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PoolSwimTiredCheck run: the rule rows (only an autonomous EA pass of a tired Sim is refused; a player order,
        //   a rested Sim, EA's own refusal and the switch off keep EA's answer) and the live count of Sims that have
        //   Fatigued / Exhausted / ExhaustedPet right now.
        //   result  one line "poolswimtired result (switch on|off): would 98074=<n>, fixed dive 98070=<n>, slide 98071=<n>,
        //           snorkel 98072=<n>, ladder 98073=<n>, errors 98075=<n>", also to ts3native.log
        public static object PoolSwimTiredCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("poolswimtired");
            if (what == "result")
            {
                string line = "poolswimtired result (switch " + (on ? "on" : "off") + "): would 98074=" + c[kFgpWould] + ", fixed dive 98070=" + c[kFgpDive] + ", slide 98071=" + c[kFgpSlide]
                    + ", snorkel 98072=" + c[kFgpSnorkel] + ", ladder 98073=" + c[kFgpLadder] + ", errors 98075=" + c[kFgpErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "poolswimtired <run|result>";
            bool rows = FgpRule(true, true, true, true) && !FgpRule(true, false, true, true) && !FgpRule(true, true, false, true)
                && !FgpRule(false, true, true, true) && !FgpRule(true, true, true, false)
                && FgpMermaid(true, true) && !FgpMermaid(true, false) && !FgpMermaid(false, true);
            int sims = 0, tired = 0;
            foreach (Sims3.Gameplay.Actors.Sim s in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Actors.Sim>())
            {
                if (s == null || s.HasBeenDestroyed) continue;
                sims++;
                if (FgpTired(s)) tired++;
            }
            string verdict = !rows ? "UNEXPECTED" : sFgpSnorkelDef == null ? "NOT FOUND" : on ? "FIXED" : "BROKEN";
            return "poolswimtired check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sims + " Sims, " + tired + " tired; verdict: " + verdict
                + "; dive 98070=" + c[kFgpDive] + ", slide 98071=" + c[kFgpSlide] + ", snorkel 98072=" + c[kFgpSnorkel] + ", ladder 98073=" + c[kFgpLadder] + ", would 98074=" + c[kFgpWould] + ", errors 98075=" + c[kFgpErrors];
        }
    }
}
