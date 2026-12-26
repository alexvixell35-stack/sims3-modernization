namespace Ts3Fixes
{
    // pregmoodunsub harness check (docs/5007). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PregMoodUnsubCheck run: the pure rows of the fix's decision.
        //   result  one line "pregmoodunsub result (switch on|off): would 43671=, fixed 43670=, errors 43672=" (also to ts3native.log)
        public static object PregMoodUnsubCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("pregmoodunsub");
            if (what == "result")
            {
                string line = "pregmoodunsub result (switch " + (on ? "on" : "off") + "): would 43671=" + c[43671] + ", fixed 43670=" + c[43670]
                    + ", errors 43672=" + c[43672];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "pregmoodunsub <run|result>";
            bool rows = PmuAction(true, true) == 2 && PmuAction(false, true) == 1 && PmuAction(true, false) == 0;
            return "pregmoodunsub check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}
