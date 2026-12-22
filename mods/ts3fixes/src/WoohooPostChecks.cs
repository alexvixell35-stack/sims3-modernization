namespace Ts3Fixes
{
    // woohoopost harness check (docs/5005). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // WoohooPostCheck run: the pure rows of the fix's decision.
        //   result  one line "woohoopost result (switch on|off): would 43651=, fixed 43650=, errors 43652=" (also to ts3native.log)
        public static object WoohooPostCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("woohoopost");
            if (what == "result")
            {
                string line = "woohoopost result (switch " + (on ? "on" : "off") + "): would 43651=" + c[43651] + ", fixed 43650=" + c[43650]
                    + ", errors 43652=" + c[43652] + ", cave 43653=" + c[43653] + ", train 43654=" + c[43654];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "woohoopost <run|result>";
            bool rows = WpAction(true, true, true) == 2 && WpAction(false, true, true) == 1 && WpAction(true, false, true) == 0 && WpAction(true, true, false) == 0;
            return "woohoopost check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}
