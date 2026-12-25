namespace Ts3Fixes
{
    // emigratemarriage / emigratekin harness checks (docs/12397). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        static object EmgReport(string name, string what, bool rows, bool hooks, string counters)
        {
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { string line = head + counters; DiagLine(line); return line; }
            if (what != "run") return name + " <run|result>";
            return head + "rows " + rows + ", hooks " + hooks + "; verdict: " + (rows && hooks ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object EmigrateMarriageCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = EmgRelink(false, false, true, true) && !EmgRelink(true, false, true, true) && !EmgRelink(false, true, true, true) && !EmgRelink(true, true, true, true)
                && !EmgRelink(false, false, false, true) && !EmgRelink(false, false, true, false);
            return EmgReport("emigratemarriage", what, rows, sEmgSwaps == 1, "would 119511=" + c[kEmgWould] + ", fixed 119512=" + c[kEmgFixed] + ", errors 119513=" + c[kEmgErrors]);
        }

        public static object EmigrateKinCheck(string what)
        {
            int[] c = PatchCounters();
            bool rows = EmkWeight(1f, true, false, 0.5f) == 0.5f && EmkWeight(0.5f, true, true, 0.5f) == 0.5f && EmkWeight(1f, false, false, 0.5f) == 1f && EmkWeight(0f, true, false, 0.5f) == 0f;
            return EmgReport("emigratekin", what, rows, sEmkSwaps == 1, "would 119521=" + c[kEmkWould] + ", fixed 119522=" + c[kEmkFixed] + ", errors 119523=" + c[kEmkErrors]);
        }
    }
}
