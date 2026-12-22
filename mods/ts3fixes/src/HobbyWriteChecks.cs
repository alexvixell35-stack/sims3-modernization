namespace Ts3Fixes
{
    // Harness checks of HobbyWrite.cs (docs/8203). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object NovelpartpayCheck(string what) { return HwrCheck("novelpartpay", what, kHwrPay); }
        public static object ScreenplaytitleCheck(string what) { return HwrCheck("screenplaytitle", what, kHwrPlay); }
        public static object BookidclashCheck(string what) { return HwrCheck("bookidclash", what, kHwrBook); }

        // would / fixed / errors are three slots in a row
        static object HwrCheck(string sw, string what, int would)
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
            bool rows = HwrMissed(14.6f, 21.9f, 20f) == 1 && HwrMissed(14f, 20.5f, 20f) == 0 && HwrMissed(21.9f, 29f, 20f) == 0 && HwrMissed(10f, 65f, 20f) == 3 && HwrMissed(75f, 130f, 20f) == 1 && HwrMissed(81f, 100f, 20f) == 0
                && HwrFree("a", delegate (string t) { return false; }) == "a" && HwrFree("a", delegate (string t) { return t == "a" || t == "a 2"; }) == "a 3";
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
