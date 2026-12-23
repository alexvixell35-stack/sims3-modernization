namespace Ts3Fixes
{
    // Harness checks of SmallLeads.cs (docs/12283). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PetbathawayCheck(string what) { return SmlCheck("petbathaway", what, kSmlBath); }
        public static object NpcmoveinbusyCheck(string what) { return SmlCheck("npcmoveinbusy", what, kSmlMove); }
        public static object CouponorphanCheck(string what) { return SmlCheck("couponorphan", what, kSmlCoupon); }
        public static object HarplasersCheck(string what) { return SmlCheck("harplasers", what, kSmlHarp); }

        // would / fixed / errors are three slots in a row
        static object SmlCheck(string sw, string what, int would)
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
            bool rows = SmlYesLost("a", "a") && !SmlYesLost("a", "b") && !SmlYesLost(null, "a") && !SmlYesLost(null, null)
                && SmlLeftOver(true, false) && !SmlLeftOver(false, false) && !SmlLeftOver(true, true)
                && SmlLasersLeft(true, true, false) && !SmlLasersLeft(false, true, false) && !SmlLasersLeft(true, false, false) && !SmlLasersLeft(true, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
