namespace Ts3Fixes
{
    // treehousetrait harness check (docs/5004). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TreehouseTraitCheck run: the pure rows of the fix's decision.
        //   result  one line "treehousetrait result (switch on|off): would 43641=, fixed 43640=, errors 43642=" (also to ts3native.log)
        public static object TreehouseTraitCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("treehousetrait");
            if (what == "result")
            {
                string line = "treehousetrait result (switch " + (on ? "on" : "off") + "): would 43641=" + c[43641] + ", fixed 43640=" + c[43640]
                    + ", errors 43642=" + c[43642];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "treehousetrait <run|result>";
            bool rows = TtAction(true, false, true, false, false, 2) == 2 && TtAction(false, false, true, false, false, 2) == 1 && TtAction(true, false, true, true, false, 2) == 0 && TtAction(true, true, true, false, false, 2) == 0 && TtAction(true, false, false, false, false, 2) == 0 && TtAction(true, false, true, false, true, 2) == 0 && TtAction(true, false, true, false, false, 0) == 0;
            return "treehousetrait check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}
