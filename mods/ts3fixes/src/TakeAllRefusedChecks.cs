namespace Ts3Fixes
{
    // takeallrefused harness check (docs/3701). Read-only.
    public static partial class Fixes
    {
        // TakeAllRefusedCheck run: pure rows of TarPlan; result: one line "takeallrefused result (switch on|off): would 35808=,
        // fixed 35809=, put back 35810=, errors 35811=, clicks 35812=" (also to ts3native.log for the queue's logRequire).
        public static object TakeAllRefusedCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("takeallrefused");
            string counters = "would 35808=" + c[35808] + ", fixed 35809=" + c[35809] + ", put back 35810=" + c[35810] + ", errors 35811=" + c[35811] + ", clicks 35812=" + c[35812];
            if (what == "result")
            {
                string line = "takeallrefused result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "takeallrefused <run|result>";
            bool rows = TarPlan(true, true) == 0 && TarPlan(true, false) == 0 && TarPlan(false, false) == 1 && TarPlan(false, true) == 2;
            return "takeallrefused check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
