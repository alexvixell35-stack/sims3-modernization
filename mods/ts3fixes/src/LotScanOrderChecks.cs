namespace Ts3Fixes
{
    // lotscanorder harness check (docs/3405). Read-only.
    public static partial class Fixes
    {
        //   result  "lotscanorder result (switch on|off): would 34050=, fixed 34051=, errors 34052=" (also to ts3native.log)
        public static object LotScanOrderCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("lotscanorder");
            string line = "lotscanorder result (switch " + (on ? "on" : "off") + "): would 34050=" + c[kLsoWould] + ", fixed 34051=" + c[kLsoFixed] + ", errors 34052=" + c[kLsoErrors];
            if (what == "result") DiagLine(line);
            return line;
        }
    }
}
