namespace Ts3Fixes
{
    // prefvenuerefresh harness check (docs/3407). Read-only.
    public static partial class Fixes
    {
        //   result  "prefvenuerefresh result (switch on|off): would 34070=, fixed 34071=, errors 34072=" (also to ts3native.log)
        public static object PrefVenueRefreshCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("prefvenuerefresh");
            string line = "prefvenuerefresh result (switch " + (on ? "on" : "off") + "): would 34070=" + c[kPvrWould] + ", fixed 34071=" + c[kPvrFixed] + ", errors 34072=" + c[kPvrErrors];
            if (what == "result") DiagLine(line);
            return line;
        }
    }
}
