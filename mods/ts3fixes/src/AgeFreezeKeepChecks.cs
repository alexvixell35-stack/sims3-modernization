namespace Ts3Fixes
{
    // Harness check of AgeFreezeKeep.cs (docs/12563). Read-only.
    public static partial class Fixes
    {
        // AgefreezekeepCheck run: the pure rows; result: one line "agefreezekeep result (switch on|off): would N=, fixed N=,
        // errors N=" (also to ts3native.log for the queue's logRequire)
        public static object AgefreezekeepCheck(string what)
        {
            int[] c = PatchCounters();
            string arm = "(switch " + (ShortcutOn("agefreezekeep") ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "agefreezekeep result " + arm + ": would " + kAfkWould + "=" + c[kAfkWould] + ", fixed " + (kAfkWould + 1) + "=" + c[kAfkWould + 1]
                    + ", errors " + (kAfkWould + 2) + "=" + c[kAfkWould + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "agefreezekeep <run|result>";
            bool rows = AfkThawed(true, true, true, false, false) && !AfkThawed(false, true, true, false, false) && !AfkThawed(true, false, true, false, false)
                && !AfkThawed(true, true, false, false, false) && !AfkThawed(true, true, true, true, false) && !AfkThawed(true, true, true, false, true);
            return "agefreezekeep check " + arm + ": rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : ShortcutOn("agefreezekeep") ? "FIXED" : "BROKEN");
        }
    }
}
