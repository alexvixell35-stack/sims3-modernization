namespace Ts3Fixes
{
    // snorkelshellcount harness check (docs/2151). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SnorkelShellCountCheck run: the pure rule rows (EA's +1 taken back only with the switch on, a raised count and no shell
        //   made) and whether the hooks went in.
        //   result  one line "snorkelshellcount result (switch on|off): would 28657=<n>, fixed 28656=<n>, shells 28659=<n>,
        //   errors 28658=<n>", also to ts3native.log
        public static object SnorkelShellCountCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("snorkelshellcount");
            if (what == "result")
            {
                string line = "snorkelshellcount result (switch " + (on ? "on" : "off") + "): would " + kSscWould + "=" + c[kSscWould]
                    + ", fixed " + kSscFixed + "=" + c[kSscFixed] + ", shells " + kSscShell + "=" + c[kSscShell] + ", errors " + kSscErrors + "=" + c[kSscErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "snorkelshellcount <run|result>";
            bool rows = SscUncount(true, 1, false) && !SscUncount(true, 1, true) && !SscUncount(true, 0, false) && !SscUncount(false, 1, false);
            bool hooked = Instantiator.kSnorkelShellCount && sSscType != null;
            string verdict = !rows ? "UNEXPECTED" : sSscType == null ? "NOT FOUND" : !hooked ? "NOT HOOKED (off at load)" : on ? "FIXED" : "BROKEN";
            return "snorkelshellcount check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; fixed " + kSscFixed + "=" + c[kSscFixed]
                + ", would " + kSscWould + "=" + c[kSscWould] + ", shells " + kSscShell + "=" + c[kSscShell] + ", errors " + kSscErrors + "=" + c[kSscErrors];
        }
    }
}
