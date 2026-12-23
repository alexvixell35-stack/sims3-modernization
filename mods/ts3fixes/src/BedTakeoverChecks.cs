namespace Ts3Fixes
{
    // bedtakenover / woohoosleepowner / partnerbed harness checks (docs/12303). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BedTakenOverCheck(string what) { return BtoCheck("bedtakenover", what, kBtoTaken); }
        public static object WooHooSleepOwnerCheck(string what) { return BtoCheck("woohoosleepowner", what, kBtoWooHoo); }
        public static object PartnerBedCheck(string what) { return BtoCheck("partnerbed", what, kBtoPartner); }

        static object BtoCheck(string sw, string what, int would)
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
            bool rows = BtoStale(true, false) && !BtoStale(true, true) && !BtoStale(false, false)
                && BtoLoses(true, false, false) && BtoLoses(false, true, false) && BtoLoses(false, false, true) && !BtoLoses(false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }

        // For the forced repro: the pass after a load, once more, with the switch as it is now
        public static object BedTakenOverLoadPass(string what) { BtoWorldLoad(); return BtoCheck("bedtakenover", "result", kBtoTaken); }
    }
}
