namespace Ts3Fixes
{
    // sppickfast harness check (docs/4007). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SpPickFastCheck run: rows for the reservoir rule (each of 4 passing items is the pick for exactly one draw sequence
        // share 1/4), plus the swap state.
        //   result  one line "sppickfast result (switch on|off): would 37670=, fixed 37671=, fixed 37672=, errors 37673=" (also to ts3native.log)
        public static object SpPickFastCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 37670=" + c[kPqWould] + ", fixed 37671=" + c[kPqHh] + ", fixed 37672=" + c[kPqSim] + ", errors 37673=" + c[kPqErrors];
            if (what == "result")
            {
                string line = "sppickfast result (switch " + (ShortcutOn("sppickfast") ? "on" : "off") + "): " + counters + "; selectors " + (sPqSwapped ? "swapped" : "not swapped") + PqUnderText();
                DiagLine(line);
                return line;
            }
            if (what != "run") return "sppickfast <run|result>";
            bool on = ShortcutOn("sppickfast");
            // Exhaust every draw sequence for 4 items (r_n in [0, n-1]): each item must end as the pick in exactly 1/4 of them.
            int[] wins = new int[4];
            int total = 0;
            for (int r2 = 0; r2 < 2; r2++) for (int r3 = 0; r3 < 3; r3++) for (int r4 = 0; r4 < 4; r4++)
            {
                int[] r = { 0, r2, r3, r4 };
                int pick = -1;
                for (int i = 0; i < 4; i++) if (PqTakes(i + 1, r[i])) pick = i;
                wins[pick]++; total++;
            }
            bool rows = total == 24 && wins[0] == 6 && wins[1] == 6 && wins[2] == 6 && wins[3] == 6 && PqTakes(1, 5) && !PqTakes(3, 1);
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "sppickfast check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", selectors " + (sPqSwapped ? "swapped" : "not swapped")
                + "; verdict: " + verdict + "; " + counters + PqUnderText();
        }

        // Which picks go to a fix that lies under ours (homelesskin, occultreason; docs/4007 "Together with other fixes").
        static string PqUnderText() { return "; handed over: move-ins " + (sPqHhUnder ? "yes" : "no") + ", new occults " + (sPqSimUnder ? "yes" : "no"); }
    }
}
