namespace Ts3Fixes
{
    // poolswimtired harness check (docs/2167). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PoolSwimTiredCheck run: the rule rows (only an autonomous EA pass of a tired Sim is refused; a player order,
        //   a rested Sim, EA's own refusal and the switch off keep EA's answer) and the live count of Sims that have
        //   Fatigued / Exhausted / ExhaustedPet right now.
        //   result  one line "poolswimtired result (switch on|off): would 28724=<n>, fixed dive 28720=<n>, slide 28721=<n>,
        //           snorkel 28722=<n>, ladder 28723=<n>, errors 28725=<n>", also to ts3native.log
        public static object PoolSwimTiredCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("poolswimtired");
            if (what == "result")
            {
                string line = "poolswimtired result (switch " + (on ? "on" : "off") + "): would 28724=" + c[kFgpWould] + ", fixed dive 28720=" + c[kFgpDive] + ", slide 28721=" + c[kFgpSlide]
                    + ", snorkel 28722=" + c[kFgpSnorkel] + ", ladder 28723=" + c[kFgpLadder] + ", errors 28725=" + c[kFgpErrors];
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
                + "; dive 28720=" + c[kFgpDive] + ", slide 28721=" + c[kFgpSlide] + ", snorkel 28722=" + c[kFgpSnorkel] + ", ladder 28723=" + c[kFgpLadder] + ", would 28724=" + c[kFgpWould] + ", errors 28725=" + c[kFgpErrors];
        }
    }
}
