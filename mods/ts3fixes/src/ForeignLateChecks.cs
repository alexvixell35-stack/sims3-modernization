namespace Ts3Fixes
{
    // Harness check of ForeignLate.cs (docs/12542). Read-only.
    public static partial class Fixes
    {
        // ForeignlateCheck run: the pure rows; result: one line "foreignlate result (switch on|off): would N=, fixed N=,
        // errors N=" (also to ts3native.log for the queue's logRequire)
        public static object ForeignlateCheck(string what)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn("foreignlate") ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "foreignlate result " + arm + ": would " + kFvlWould + "=" + c[kFvlWould] + ", fixed " + (kFvlWould + 1) + "=" + c[kFvlWould + 1]
                    + ", errors " + (kFvlWould + 2) + "=" + c[kFvlWould + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "foreignlate <run|result>";
            // hours: booked 9, EA's no-show from 11 on; day 2
            bool rows = FvlWait(false, false, true, 59, 59, 57, 1) && FvlWait(false, false, true, 70, 59, 57, 1) && !FvlWait(false, false, true, 71, 59, 57, 1)
                && !FvlWait(false, false, true, 73, 59, 57, 1) && !FvlWait(false, false, true, 58, 59, 57, 1) && !FvlWait(true, false, true, 60, 59, 57, 1)
                && !FvlWait(false, true, true, 60, 59, 57, 1) && !FvlWait(false, false, false, 60, 59, 57, 1);
            return "foreignlate check " + arm + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn("foreignlate") ? "FIXED" : "BROKEN");
        }
    }
}
