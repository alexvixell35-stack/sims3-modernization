namespace Ts3Fixes
{
    // selfpickupcarrier / botcaregiver harness check (docs/4105). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ToddlerCarerCheck run: TcPick rows (tie kept, bot skipped, idle / not carrying tiers). result: one line
        //   "toddlercarer result (carrier on|off, bot on|off): would carrier 38251=, would bot 38253=, fixed carrier 38250=,
        //   fixed bot 38252=, errors 38254=" (to ts3native.log too)
        public static object ToddlerCarerCheck(string what)
        {
            int[] c = PatchCounters();
            bool onC = ShortcutOn("selfpickupcarrier"), onB = ShortcutOn("botcaregiver");
            string counters = "would carrier 38251=" + c[kTcrCarrierWould] + ", would bot 38253=" + c[kTcrBotWould] + ", fixed carrier 38250=" + c[kTcrCarrier]
                + ", fixed bot 38252=" + c[kTcrBot] + ", errors 38254=" + c[kTcrErrors];
            string sw = "(carrier " + (onC ? "on" : "off") + ", bot " + (onB ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "toddlercarer result " + sw + ": " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "toddlercarer <run|result>";
            // tie: row 0 idle, row 1 busy, same score -> EA's SortedList keeps only row 1 (busy) and picks it; ours keeps both, row 0.
            // bot: row 1 is an unchipped bot (eligible for EA without carrier parameters). carrying: nobody idle, row 0 carries.
            int[] s = { 5, 5 }; bool[] all = { true, true }, idleTie = { true, false }, none = { false, false };
            bool tie = TcPick(s, all, idleTie, none, true) == 1 && TcPick(s, all, idleTie, none, false) == 0;
            int[] s2 = { 1, 9 }; bool[] bot = { false, true }, idle2 = { true, true };
            bool botRow = TcPick(s2, all, idle2, none, true) == 0 && TcPick(s2, bot, idle2, none, false) == 1;
            int[] s3 = { 1, 2 }; bool[] carry = { true, false };
            bool tier = TcPick(s3, all, none, carry, true) == 0 && TcPick(s3, all, none, carry, false) == 1;
            bool rows = tie && botRow && tier;
            return "toddlercarer check " + sw + ": body " + BodyWord(sTcrBody) + ", rows=" + rows + " (tie " + tie + ", bot " + botRow + ", carrying " + tier + "); verdict: "
                + (!rows ? "UNEXPECTED" : onC && onB ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
