namespace Ts3Fixes
{
    // promsteal harness check (docs/2546). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PromStealCheck run: decision rows and whether EA's members were found; result: counters 13450-13453 and 14200, also written to ts3native.log.
        public static object PromStealCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "promsteal: would 14200=" + c[kPsWould] + ", npc 13450=" + c[kPsNpc] + ", hh 13451=" + c[kPsHh] + ", hh left 13452=" + c[kPsHhLeft] + ", errors 13453=" + c[kPsErrors];
            if (what == "result")
            {
                string line = "promsteal result (switch " + (ShortcutOn("promsteal") ? "on" : "off") + "): would 14200=" + c[kPsWould] + ", fixed 13450=" + c[kPsNpc]
                    + ", errors 13453=" + c[kPsErrors] + ", fixed hh 13451=" + c[kPsHh] + ", hh left 13452=" + c[kPsHhLeft];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "promsteal <run|result>";
            bool on = ShortcutOn("promsteal");
            bool rows = PsNeedsBreakUp(true, true, true) && !PsNeedsBreakUp(true, false, true) && !PsNeedsBreakUp(true, true, false) && !PsNeedsBreakUp(false, true, true);
            bool members = sPsGetDate != null && sPsCleanUp != null;
            string verdict = !rows || !members ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "promsteal check (switch " + (on ? "on" : "off") + ", hh " + (ShortcutOn("promstealhh") ? "on" : "off") + "): rows=" + rows + ", members=" + members
                + "; verdict: " + verdict + "; " + counters;
        }
    }
}
