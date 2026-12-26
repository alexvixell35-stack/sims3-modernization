namespace Ts3Fixes
{
    // botcopyrules harness check (docs/2203). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BotCopyRulesCheck run: the two rules. Rows: a Plumbot without the love chip is refused, one with it or a human is
        //   not; the phone lists a non-graduating Plumbot with no academic career, the computer does not; neither lists an NPC
        //   roommate; a student is listed by both; a graduating Plumbot by neither.
        //   result  one line "botcopyrules result (switch on|off): sauna would 29664=, refused 29665=, ea yes 29666=,
        //           picker would 29667=, rebuilt 29668=, added 29669=, errors 29670=" (also to ts3native.log for the queue)
        public static object BotCopyRulesCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("botcopyrules");
            string counters = "sauna would 29664=" + c[kBcrSaunaWould] + ", refused 29665=" + c[kBcrSaunaFixed] + ", ea yes 29666=" + c[kBcrSaunaYes]
                + ", picker would 29667=" + c[kBcrPickWould] + ", rebuilt 29668=" + c[kBcrPickFixed] + ", added 29669=" + c[kBcrPickAdded] + ", errors 29670=" + c[kBcrErrors1352];
            if (what == "result")
            {
                string line = "botcopyrules result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "botcopyrules <run|result>";
            bool rows = BcrChiplessBot(true, false) && !BcrChiplessBot(true, true) && !BcrChiplessBot(false, false)
                && BcrPhoneLists(false, false, true, false) && !BcrComputerLists(false, false)
                && !BcrPhoneLists(true, true, true, false) && !BcrComputerLists(true, true)
                && BcrPhoneLists(false, true, false, false) && BcrComputerLists(false, true)
                && !BcrPhoneLists(false, false, true, true) && !BcrPhoneLists(false, false, false, false);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "botcopyrules check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}
