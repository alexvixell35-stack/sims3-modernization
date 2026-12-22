namespace Ts3Fixes
{
    // mealcallbusy harness check (docs/2810). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // MealCallBusyCheck run: the rule rows (not busy = EA's push; asleep / social / other situation = skipped with the
        //   switch on). result: one line "mealcallbusy result (switch on|off): would 30200=, situation 30201=, asleep 30202=,
        //   social 30203=, errors 30204=" (also to ts3native.log for the queue's logRequire).
        public static object MealCallBusyCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("mealcallbusy");
            string counters = "would 30200=" + c[kMcbWould] + ", situation 30201=" + c[kMcbSituation] + ", asleep 30202=" + c[kMcbAsleep]
                + ", social 30203=" + c[kMcbSocial] + ", errors 30204=" + c[kMcbErrors];
            if (what == "result")
            {
                string line = "mealcallbusy result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "mealcallbusy <run|result>";
            bool rows = McbReason(false, false, false) == 0 && McbReason(true, false, false) == 1 && McbReason(false, true, false) == 2
                && McbReason(false, false, true) == 3 && McbReason(true, true, true) == 2 && McbReason(true, false, true) == 3;
            return "mealcallbusy check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
