namespace Ts3Fixes
{
    // npcclubs harness check (docs/12409). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // run: the pure rules and the hook. result: the counter line, also written to ts3native.log.
        public static object NpcClubsCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "would 119841=" + c[kNcbWould] + ", fixed 119842=" + c[kNcbJoined] + ", no club suits 119843=" + c[kNcbNone] + ", errors 119844=" + c[kNcbErrors];
            string head = "npcclubs " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn("npcclubs") ? "on" : "off") + "): ";
            if (what == "result") { string line = head + counters; DiagLine(line); return line; }
            if (what != "run") return "npcclubs <run|result>";
            int asked = 0;
            // Monday to Friday (EA's flags 2 to 32): every pupil has exactly one day
            for (ulong id = 0; id < 5; id++) for (uint day = 2; day <= 32; day <<= 1) if (NcbHisDay(id, day)) asked += 1 << (4 * (int)id);
            bool rows = asked == 0x11111 && NcbBetter(0, 5, -1, 0) && NcbBetter(3, 9, 2, 1) && NcbBetter(2, 1, 2, 4) && !NcbBetter(2, 4, 2, 1) && !NcbBetter(1, 0, 2, 4);
            return head + "rows " + rows + ", hook " + (sNcbSwaps > 0) + "; verdict: " + (rows && sNcbSwaps > 0 ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
