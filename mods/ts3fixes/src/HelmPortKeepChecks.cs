namespace Ts3Fixes
{
    // helmportkeep harness check (docs/2650). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HelmPortKeepCheck run: the decision rows (port put back only when the boat was Docked, still is, and its port changed;
        //   switch off -> would; old gangway taken -> EA's result) and the counters.
        //   result  one line "helmportkeep result (switch on|off): would 108014=, kept abandon 108012=, kept move 108013=,
        //           taken 108016=, errors 108015=" (also to ts3native.log for the queue's logRequire)
        public static object HelmPortKeepCheck(string what)
        {
            int[] c = PatchCounters();
            string sw = ShortcutOn("helmportkeep") ? "on" : "off";
            string counters = "would 108014=" + c[kHpkWould] + ", kept abandon 108012=" + c[kHpkAbandon] + ", kept move 108013=" + c[kHpkMove]
                + ", taken 108016=" + c[kHpkTaken] + ", errors 108015=" + c[kHpkErrors];
            if (what == "result")
            {
                string line = "helmportkeep result (switch " + sw + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "helmportkeep <run|result>";
            bool rows = HpkDecide(true, true, true, true, true, true) == 2 && HpkDecide(true, true, true, true, false, true) == 1
                && HpkDecide(true, true, true, true, true, false) == 3 && HpkDecide(true, true, false, true, true, true) == 0
                && HpkDecide(false, true, true, true, true, true) == 0 && HpkDecide(true, false, true, true, true, true) == 0
                && HpkDecide(true, true, true, false, true, true) == 0;
            return "helmportkeep check (switch " + sw + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : sw == "on" ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
