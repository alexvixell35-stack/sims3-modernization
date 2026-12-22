namespace Ts3Fixes
{
    // evremoveskip / evthrowkeep harness check (docs/3100). Read-only.
    public static partial class Fixes
    {
        // EvRemoveCheck run: the decision table of ErsDecide (no game state).
        //   result      "evremoveskip result (switch on|off): would 32200=, tombed 32201=, skipped 32202=, errors 32203=, loop 32204="
        //   keepresult  "evthrowkeep result (switch on|off): would 32208=, kept 32209=, dropped 32210=, errors 32211="
        //   (both also to ts3native.log for the queue's logRequire)
        public static object EvRemoveCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("evremoveskip"), keep = ShortcutOn("evthrowkeep");
            if (what == "result")
            {
                string line = "evremoveskip result (switch " + (on ? "on" : "off") + "): would 32200=" + c[kErsWould] + ", tombed 32201=" + c[kErsTombed]
                    + ", skipped 32202=" + c[kErsSkipped] + ", errors 32203=" + c[kErsErrors] + ", loop 32204=" + c[kErsLoopTombed];
                DiagLine(line);
                return line;
            }
            if (what == "keepresult")
            {
                string line = "evthrowkeep result (switch " + (keep ? "on" : "off") + "): would 32208=" + c[kEtkWould] + ", kept 32209=" + c[kEtkKept]
                    + ", dropped 32210=" + c[kEtkDropped] + ", errors 32211=" + c[kEtkErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "evremove <run|result|keepresult>";
            bool rows =
                ErsDecide(false, true, true, false, false, true, true, 0) == 0        // not in a walk: EA's body
                && ErsDecide(true, true, true, false, false, true, false, 0) == 2     // removed by other code during the walk: tomb
                && ErsDecide(true, true, true, false, false, false, false, 0) == 0    // the same, switch off
                && ErsDecide(true, false, true, false, false, true, false, 0) == 0    // not in the list (queued add, second removal)
                && ErsDecide(true, true, false, true, false, true, true, 0) == 2      // the walk's own removal after "Remove": tomb, never kept
                && ErsDecide(true, true, false, false, false, true, false, 0) == 2    // the walk's catch, keep off: EA's removal, tombed
                && ErsDecide(true, true, false, false, false, false, true, 0) == 1    // the catch, keep on, first throw: kept
                && ErsDecide(true, true, false, false, false, false, true, kEtkMax - 2) == 1
                && ErsDecide(true, true, false, false, false, false, true, kEtkMax - 1) == 0  // at the cap: EA's removal
                && ErsDecide(true, true, true, false, false, false, true, 0) == 0     // other code's removal is never refused
                && ErsDecide(true, true, false, false, true, true, true, 0) == 0;     // the tomb itself: EA's body
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "evremove check (evremoveskip " + (on ? "on" : "off") + ", evthrowkeep " + (keep ? "on" : "off") + ", hooked " + sErsHooked + "): rows=" + rows
                + "; verdict: " + verdict + "; would 32200=" + c[kErsWould] + ", tombed 32201=" + c[kErsTombed] + ", skipped 32202=" + c[kErsSkipped] + ", errors 32203=" + c[kErsErrors];
        }
    }
}
