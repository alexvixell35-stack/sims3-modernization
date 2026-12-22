namespace Ts3Fixes
{
    // voodoosleepwait harness check (docs/2201). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // VoodooSleepWaitCheck run: the wait rule for a still sleeping victim. Rows: any exit reason of the caster or a destroyed
        //   victim ends the wait at once (minute 0) and before the cap; with neither it waits under the cap and ends at it.
        //   result  one line "voodoosleepwait result (switch on|off): would 29648=, ended by an exit reason 29649=, capped 29650=,
        //           errors 29651=" (also to ts3native.log for the queue's logRequire)
        public static object VoodooSleepWaitCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("voodoosleepwait");
            string counters = "would 29648=" + c[kVswWould] + ", ended by an exit reason 29649=" + c[kVswExit] + ", capped 29650=" + c[kVswCap]
                + ", errors 29651=" + c[kVswErrors];
            if (what == "result")
            {
                string line = "voodoosleepwait result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "voodoosleepwait <run|result>";
            float cap = 5f;
            bool rows = VswStep(false, true, 0f, cap) == kVswEndExit
                && VswStep(true, false, 0f, cap) == kVswEndExit
                && VswStep(false, false, 4.9f, cap) == kVswGo
                && VswStep(false, false, 5f, cap) == kVswEndCap
                && VswStep(false, true, 99f, cap) == kVswEndExit;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "voodoosleepwait check (switch " + (on ? "on" : "off") + ", cap " + Instantiator.kVoodooSleepWaitMinutes + " sim-min): rows=" + rows
                + "; verdict: " + verdict + "; " + counters;
        }
    }
}
