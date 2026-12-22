namespace Ts3Fixes
{
    // oceanplayquiet harness check (docs/2691).
    public static partial class Fixes
    {
        // OceanPlayQuietCheck run: memo life rows, memo size, running count (read-only).
        //   clear   forgets every remembered lot (repro setup: an earlier natural failure must not end the forced run at start)
        //   result  one line "oceanplayquiet result (switch on|off): would 28963=, fixed 28960=, test refused 28961=, run refused 28962=, errors 28964="
        //           (also to ts3native.log for the queue's logRequire)
        public static object OceanPlayQuietCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "oceanplayquiet result (switch " + (ShortcutOn("oceanplayquiet") ? "on" : "off") + "): would " + kOpqWould + "=" + c[kOpqWould]
                    + ", fixed " + kOpqFixed + "=" + c[kOpqFixed] + ", test refused " + kOpqTestRefused + "=" + c[kOpqTestRefused]
                    + ", run refused " + kOpqRunRefused + "=" + c[kOpqRunRefused] + ", errors " + kOpqErrors + "=" + c[kOpqErrors];
                DiagLine(line);
                return line;
            }
            if (what == "clear") { int n = sOpqMemo.Count; sOpqMemo.Clear(); return "oceanplayquiet memo cleared (" + n + " lots)"; }
            if (what != "run") return "oceanplayquiet <run|clear|result>";
            bool on = ShortcutOn("oceanplayquiet");
            bool rows = OpqLive(10, 20, 10) && OpqLive(10, 20, 19) && !OpqLive(10, 20, 20) && !OpqLive(10, 20, 9) && kOpqMemoHours > 0f;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "oceanplayquiet check (switch " + (on ? "on" : "off") + ", memo " + kOpqMemoHours + " sim-h): rows=" + rows + ", lots remembered " + sOpqMemo.Count
                + ", running " + sOpqActive.Count + "; verdict: " + verdict + "; would " + c[kOpqWould] + ", fixed " + c[kOpqFixed]
                + ", test refused " + c[kOpqTestRefused] + ", run refused " + c[kOpqRunRefused] + ", errors " + c[kOpqErrors];
        }
    }
}
