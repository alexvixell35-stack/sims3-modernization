namespace Ts3Fixes
{
    // rolewander harness check (docs/4300). Read-only.
    public static partial class Fixes
    {
        // RoleWanderCheck run: EA's branch test and the count after a pass (rows), plus whether the hook's reflection handles
        //   resolve. result: one line "rolewander result (switch on|off): would 39402=, fixed 39400=, reset 39401=, errors 39403="
        //   (also to ts3native.log for the queue's logRequire).
        public static object RoleWanderCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("rolewander");
            if (what == "result")
            {
                string line = "rolewander result (switch " + (on ? "on" : "off") + "): would 39402=" + c[kRwcWould] + ", fixed 39400=" + c[kRwcCounted]
                    + ", reset 39401=" + c[kRwcReset] + ", errors 39403=" + c[kRwcErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "rolewander <run|result>";
            bool rows = RwcWanderBranch(0, 3, 5f, 18f) && !RwcWanderBranch(3, 3, 5f, 18f) && !RwcWanderBranch(1, 3, 18f, 18f)
                && RwcNext(0, true, true) == 1 && RwcNext(2, true, true) == 3 && RwcNext(3, false, true) == 0 && RwcNext(2, true, false) == 2;
            bool handles = sRwcCount != null && sRwcLast != null && sRwcAmount != null && sRwcThreshold != null;
            string verdict = !rows || !handles ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "rolewander check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", handles=" + handles + "; verdict: " + verdict
                + "; counted 39400=" + c[kRwcCounted] + ", reset 39401=" + c[kRwcReset] + ", would 39402=" + c[kRwcWould] + ", errors 39403=" + c[kRwcErrors];
        }
    }
}
