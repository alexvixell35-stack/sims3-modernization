namespace Ts3Fixes
{
    // merchantgolot harness check (docs/4303). Read-only.
    public static partial class Fixes
    {
        // MerchantGoLotCheck run|result: result line "merchantgolot result (switch on|off): would 39431=, fixed 39430=, errors 39432="
        public static object MerchantGoLotCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("merchantgolot");
            string counters = "would 39431=" + c[kMglWould] + ", fixed 39430=" + c[kMglFixed] + ", errors 39432=" + c[kMglErrors];
            if (what == "result") { string line = "merchantgolot result (switch " + (on ? "on" : "off") + "): " + counters; DiagLine(line); return line; }
            if (what != "run") return "merchantgolot <run|result>";
            bool rows = MglSkip(true, true, true, true, true) && !MglSkip(true, true, true, true, false) && !MglSkip(true, true, true, false, true)
                && !MglSkip(false, true, true, true, true);
            return "merchantgolot check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
