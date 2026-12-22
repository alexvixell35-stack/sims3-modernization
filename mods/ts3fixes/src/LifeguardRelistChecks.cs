namespace Ts3Fixes
{
    // lifeguardrelist harness check (docs/2257). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // LifeguardRelistCheck run: the pure rules. Rows: listed, no rescue wait, no other event -> drop; waiting for a rescue or
        //   another event queued -> keep; EA found nobody with otherwise-valid Sims and a free listed id -> prune; else not.
        //   result  one line "lifeguardrelist result (switch on|off): would drop 28772=, would prune 28773=, dropped 28770=,
        //           pruned 28771=, errors 28774=" (also to ts3native.log for the queue's logRequire)
        public static object LifeguardRelistCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "lifeguardrelist result (switch " + (ShortcutOn("lifeguardrelist") ? "on" : "off") + "): would drop 28772=" + c[kLgrWouldDrop]
                    + ", would prune 28773=" + c[kLgrWouldPrune] + ", dropped 28770=" + c[kLgrDropped] + ", pruned 28771=" + c[kLgrPruned]
                    + ", errors 28774=" + c[kLgrErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "lifeguardrelist <run|result>";
            bool rows = LgrDrop(true, false, false) && !LgrDrop(true, true, false) && !LgrDrop(true, false, true) && !LgrDrop(false, false, false)
                && LgrPrune(true, 2, 1) && !LgrPrune(false, 2, 1) && !LgrPrune(true, 0, 1) && !LgrPrune(true, 2, 0);
            bool found = sLgrPushed != null && sLgrHelp != null;
            return "lifeguardrelist check (switch " + (ShortcutOn("lifeguardrelist") ? "on" : "off") + "): rows=" + rows + ", EA fields found=" + found
                + "; verdict: " + (rows && found ? "OK" : "UNEXPECTED");
        }
    }
}
