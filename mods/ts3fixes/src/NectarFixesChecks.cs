namespace Ts3Fixes
{
    // Harness checks of NectarFixes.cs (docs/7502). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object NectarMixTripCheck(string what) { return NqCheck("nectarmixtrip", what, kNqTrip); }
        public static object NectarPredictCheck(string what) { return NqCheck("nectarpredict", what, kNqTell); }
        public static object NectarMixBadgeCheck(string what) { return NqCheck("nectarmixbadge", what, kNqBadge); }
        public static object NectarCellarCheck(string what) { return NqCheck("nectarcellar", what, kNqCellar); }
        public static object NectarMenuFastCheck(string what) { return NqCheck("nectarmenufast", what, kNqMenu); }
        public static object UniBoardTabsCheck(string what) { return NqCheck("uniboardtabs", what, kNqTabs); }
        public static object VisaRandomCheck(string what) { return NqCheck("visarandom", what, kNqVisa); }

        // would / fixed / errors are three slots in a row
        static object NqCheck(string sw, string what, int would)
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
            bool rows = NqBand(0.5f, 0.6f, 1.5f) == 0 && NqBand(1f, 0.6f, 1.5f) == 1 && NqBand(1.5f, 0.6f, 1.5f) == 2 && NqTabFree(0, 0, 5) && NqTabFree(4, 0, 5) && !NqTabFree(5, 0, 5) && !NqTabFree(0, 5, 5) && !NqTabFree(3, 2, 5);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
