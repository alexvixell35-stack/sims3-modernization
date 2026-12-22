namespace Ts3Fixes
{
    // Harness checks of TownScore.cs (docs/11503). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LaundryleaveCheck(string what) { return TscCheck("laundryleave", what, kTscLaundry); }
        public static object VenuelastplaceCheck(string what) { return TscCheck("venuelastplace", what, kTscLast); }
        public static object NightdayCheck(string what) { return TscCheck("nightday", what, kTscDay); }
        public static object VenuenowantCheck(string what) { return TscCheck("venuenowant", what, kTscNowant); }
        public static object FamilyfitsCheck(string what) { return TscCheck("familyfits", what, kTscFamily); }
        public static object StaffguestsCheck(string what) { return TscCheck("staffguests", what, kTscStaff); }

        // The shadow of venuenowant: every skipped lot is scored as well while venuenowantverify is on. mismatches must be 0.
        public static object VenuenowantShadow()
        {
            int[] c = PatchCounters();
            string line = "venuenowant shadow: checked " + kTscChecked + "=" + c[kTscChecked] + ", mismatches " + kTscMismatch + "=" + c[kTscMismatch];
            DiagLine(line);
            return line;
        }

        // would / fixed / errors are three slots in a row
        static object TscCheck(string sw, string what, int would)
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
            bool rows = TscShare(30, 5, 5.6f) < 4 && TscShare(30, 0, 0.5f) == 30 && TscShare(8, 4, 5.6f) == 8 && TscShare(0, 5, 5.6f) == 0 && TscLastNight(true, 17, 4, 1) && !TscLastNight(true, 17, 4, 5) && !TscLastNight(true, 8, 20, 1) && !TscLastNight(false, 17, 4, 1)
                && TscFits(0, 3) == 0 && TscFits(0.5f, 3) == 1 && TscFits(2, 3) == 2 && TscFits(9, 3) == 3;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
