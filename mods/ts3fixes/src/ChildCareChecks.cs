namespace Ts3Fixes
{
    // Harness checks of ChildCare.cs (docs/10400). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object InfantexitfairCheck(string what) { return ChcCheck("infantexitfair", what, kChcExit); }
        public static object LetthemsleepCheck(string what) { return ChcCheck("letthemsleep", what, kChcSleep); }
        public static object ServefoodhungryCheck(string what) { return ChcCheck("servefoodhungry", what, kChcServe); }
        public static object CribchoiceCheck(string what) { return ChcCheck("cribchoice", what, kChcCrib); }
        public static object ToddlerbookgoneCheck(string what) { return ChcCheck("toddlerbookgone", what, kChcBook); }
        public static object NokidsfastCheck(string what) { return ChcCheck("nokidsfast", what, kChcNone); }

        // would / fixed / errors are three slots in a row
        static object ChcCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = ChcCalls(true, true, false, 0f) && ChcCalls(true, false, true, 0f) && ChcCalls(true, false, false, 0.5f) && !ChcCalls(true, false, false, 0f) && !ChcCalls(false, true, true, 1f) && ChcBetter(false, false, 9f, true, true, 1f) && !ChcBetter(true, true, 1f, false, false, 9f) && ChcBetter(false, true, 9f, false, false, 1f) && ChcBetter(false, true, 1f, false, true, 2f) && !ChcBetter(false, true, 2f, false, true, 2f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
