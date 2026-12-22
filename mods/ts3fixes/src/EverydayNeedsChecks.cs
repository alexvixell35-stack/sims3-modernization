namespace Ts3Fixes
{
    // Harness checks of EverydayNeeds.cs (docs/9902). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ClogavoidCheck(string what) { return EvnCheck("clogavoid", what, kEvnClog); }
        public static object AccidentrecheckCheck(string what) { return EvnCheck("accidentrecheck", what, kEvnAccident); }
        public static object HandsinkpickCheck(string what) { return EvnCheck("handsinkpick", what, kEvnHands); }
        public static object VegputdownCheck(string what) { return EvnCheck("vegputdown", what, kEvnPlate); }

        // would / fixed / errors are three slots in a row
        static object EvnCheck(string sw, string what, int would)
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
            bool rows = EvnLeave(false, true, false) && !EvnLeave(false, false, false) && !EvnLeave(true, true, false) && EvnLeave(true, true, true) && EvnInRange(-100f, -100f, -91f) && EvnInRange(-70f, -61f, -90f) && !EvnInRange(-60f, -90f, -61f) && EvnSinkRank(false, true, true, true) == 0 && EvnSinkRank(true, false, true, true) > EvnSinkRank(true, true, false, true) && EvnSinkRank(true, false, false, true) > EvnSinkRank(true, true, false, false) && EvnSinkRank(true, true, true, true) > EvnSinkRank(true, false, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
