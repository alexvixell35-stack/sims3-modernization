namespace Ts3Fixes
{
    // helmportkeep harness check (docs/2650). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // HelmPortKeepCheck run: the decision rows (port put back only when the boat was Docked, still is, and its port changed;
        //   switch off -> would; old gangway taken -> EA's result) and the counters.
        //   result  one line "helmportkeep result (switch on|off): would 28702=, kept abandon 28700=, kept move 28701=,
        //           taken 28704=, errors 28703=" (also to ts3native.log for the queue's logRequire)
        public static object HelmPortKeepCheck(string what)
        {
            int[] c = PatchCounters();
            string sw = ShortcutOn("helmportkeep") ? "on" : "off";
            string counters = "would 28702=" + c[kHpkWould] + ", kept abandon 28700=" + c[kHpkAbandon] + ", kept move 28701=" + c[kHpkMove]
                + ", taken 28704=" + c[kHpkTaken] + ", errors 28703=" + c[kHpkErrors];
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
