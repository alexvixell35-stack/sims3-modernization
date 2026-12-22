namespace Ts3Fixes
{
    // invfindallfast / invfindallitem harness check (docs/3702). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // InvFindAllFastCheck run: pure rows of IfaSkip (EA's rule and the per-item rule) and whether the hook target was found.
        //   result  one line "invfindallfast result (switch on|off): would 35816=, fixed 35817=, visits saved 35818=, errors 35819=,
        //           item would 35820=, item fixed 35821=" (also to ts3native.log for the queue's logRequire); "switch" is invfindallfast,
        //           the line also names invfindallitem's state.
        public static object InvFindAllFastCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("invfindallfast"), item = ShortcutOn("invfindallitem");
            string counters = "would 35816=" + c[35816] + ", fixed 35817=" + c[35817] + ", visits saved 35818=" + c[35818] + ", errors 35819=" + c[35819]
                + ", item would 35820=" + c[35820] + ", item fixed 35821=" + c[35821] + ", invfindallitem " + (item ? "on" : "off");
            if (what == "result")
            {
                string line = "invfindallfast result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "invfindallfast <run|result>";
            bool rows = !IfaSkip(false, true, true, true, false) && IfaSkip(true, true, false, true, true) && IfaSkip(true, false, true, false, true)
                && IfaSkip(true, false, false, true, false) && !IfaSkip(true, false, false, true, true) && !IfaSkip(true, false, false, false, false);
            string verdict = !rows ? "UNEXPECTED" : on && item ? "FIXED" : "BROKEN";
            return "invfindallfast check (switch " + (on ? "on" : "off") + ", invfindallitem " + (item ? "on" : "off") + ", closure " + (sIfaClosure != null ? "found" : "MISSING")
                + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}
