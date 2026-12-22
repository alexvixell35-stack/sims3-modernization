namespace Ts3Fixes
{
    // Harness checks of ChoreFixes.cs (docs/9603). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FreshforallCheck(string what) { return HfxCheck("freshforall", what, kHfxFresh); }
        public static object BinwaitCheck(string what) { return HfxCheck("binwait", what, kHfxBin); }
        public static object SecondtripCheck(string what) { return HfxCheck("secondtrip", what, kHfxTrip); }
        public static object LaundryskipCheck(string what) { return HfxCheck("laundryskip", what, kHfxLaundry); }
        public static object ToyskipCheck(string what) { return HfxCheck("toyskip", what, kHfxToy); }
        public static object BillawayCheck(string what) { return HfxCheck("billaway", what, kHfxBill); }

        // would / fixed / errors are three slots in a row
        static object HfxCheck(string sw, string what, int would)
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
            bool rows = HfxRaised(10, 10, 1.3f) == 13 && HfxRaised(13, 10, 1.3f) == 0 && HfxRaised(10, 10, 1f) == 0 && HfxWait(false, true, true, true, true, false) && !HfxWait(true, true, true, true, true, false) && !HfxWait(false, true, false, true, true, false) && !HfxWait(false, true, true, true, false, false) && !HfxWait(false, true, true, true, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
