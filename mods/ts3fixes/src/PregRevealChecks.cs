namespace Ts3Fixes
{
    // pregreveal harness check (docs/5003). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PregRevealCheck run: the pure rows of the fix's decision.
        //   result  one line "pregreveal result (switch on|off): would 43631=, fixed 43630=, errors 43632=" (also to ts3native.log)
        public static object PregRevealCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("pregreveal");
            if (what == "result")
            {
                string line = "pregreveal result (switch " + (on ? "on" : "off") + "): would 43631=" + c[43631] + ", fixed 43630=" + c[43630]
                    + ", errors 43632=" + c[43632] + ", guard 43633=" + c[43633];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "pregreveal <run|result>";
            bool rows = PrvAction(true, 31, 24, 70, false, false, false) == 2 && PrvAction(false, 31, 24, 70, false, false, false) == 1 && PrvAction(true, 24, 24, 70, false, false, false) == 0 && PrvAction(true, 70, 24, 70, false, false, false) == 0 && PrvAction(true, 31, 24, 70, true, false, false) == 0 && PrvAction(true, 31, 24, 70, false, true, false) == 0 && PrvAction(true, 31, 24, 70, false, false, true) == 0;
            return "pregreveal check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}
