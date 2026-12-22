namespace Ts3Fixes
{
    // prefvenuedefer harness check (docs/3408). Read-only.
    public static partial class Fixes
    {
        //   result  "prefvenuedefer result (switch on|off): would 34080=, fixed 34081=, errors 34082=, runs 34083="
        //   (also to ts3native.log)
        public static object PrefVenueDeferCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("prefvenuedefer");
            string line = "prefvenuedefer result (switch " + (on ? "on" : "off") + "): would 34080=" + c[kPvdWould] + ", fixed 34081=" + c[kPvdFixed] + ", errors 34082=" + c[kPvdErrors] + ", runs 34083=" + c[kPvdRuns];
            if (what == "result") DiagLine(line);
            return line;
        }
    }
}
