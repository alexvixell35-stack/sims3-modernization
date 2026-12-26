namespace Ts3Fixes
{
    // homecountmemo harness check (docs/4304). Read-only.
    public static partial class Fixes
    {
        // HomeCountMemoCheck run|result: result line "homecountmemo result (switch on|off): would 39441=, fixed 39440=, errors 39442="
        public static object HomeCountMemoCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("homecountmemo");
            string counters = "would 39441=" + c[kHcmWould] + ", fixed 39440=" + c[kHcmHits] + ", errors 39442=" + c[kHcmErrors];
            if (what == "result") { string line = "homecountmemo result (switch " + (on ? "on" : "off") + "): " + counters; DiagLine(line); return line; }
            if (what != "run") return "homecountmemo <run|result>";
            bool rows = HcmReuse(5, 5, true, 10, 10) && !HcmReuse(5, 6, true, 10, 10) && !HcmReuse(5, 5, false, 10, 10) && !HcmReuse(5, 5, true, 10, 11)
                && !HcmReuse(long.MinValue, 0, true, -1, 0) && HcmBucket(37) == 0 && HcmBucket(38) == 1;
            return "homecountmemo check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
