namespace Ts3Fixes
{
    // Harness check of ArcadeWatch.cs (docs/12408). Read-only.
    public static partial class Fixes
    {
        // One report line for the switches of docs/12408; "result" also goes to ts3native.log.
        static object NphReport(string name, string what, bool ok, string counters)
        {
            string head = name + " " + (what == "result" ? "result" : "check") + " (switch " + (ShortcutOn(name) ? "on" : "off") + "): ";
            if (what == "result") { DiagLine(head + counters); return head + counters; }
            if (what != "run") return name + " <run|result>";
            return head + "rows and hook " + ok + "; verdict: " + (ok ? "OK" : "UNEXPECTED") + "; " + counters;
        }

        public static object ArcadeWatchCheck(string what)
        {
            int[] c = PatchCounters();
            return NphReport("arcadewatch", what, EpSwapCount(typeof(ArwScoreHook)) == 1, "would 119801=" + c[kArwWould] + ", fixed 119802=" + c[kArwFixed]
                + ", played 119803=" + c[kArwPlayed] + ", errors 119804=" + c[kArwErrors]);
        }
    }
}
