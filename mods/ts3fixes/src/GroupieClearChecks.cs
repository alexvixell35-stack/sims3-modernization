namespace Ts3Fixes
{
    // groupieclear harness check (docs/5006). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // GroupieClearCheck run: the pure rows of the fix's decision.
        //   result  one line "groupieclear result (switch on|off): would 43661=, fixed 43660=, errors 43662=" (also to ts3native.log)
        public static object GroupieClearCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("groupieclear");
            if (what == "result")
            {
                string line = "groupieclear result (switch " + (on ? "on" : "off") + "): would 43661=" + c[43661] + ", fixed 43660=" + c[43660]
                    + ", errors 43662=" + c[43662];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "groupieclear <run|result>";
            bool rows = GcAction(true, 5UL, 5UL) == 2 && GcAction(false, 5UL, 5UL) == 1 && GcAction(true, 5UL, 6UL) == 0 && GcAction(true, 0UL, 0UL) == 0;
            return "groupieclear check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}
