using System.Collections.Generic;

namespace Ts3Fixes
{
    // tombfogcache harness check (docs/4601). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TombFogCacheCheck run: pure rows (TfcSameIds, TfcPortalAdds) and the counters.
        //   result  one line "tombfogcache result (switches on|off): <switch> would <slot>=n, fixed <slot>=n; ...; errors n"
        //           (also to ts3native.log for the queue's logRequire). "switches on" = all five on.
        public static object TombFogCacheCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                bool on = ShortcutOn("tombfogactor") && ShortcutOn("tombfogalloc") && ShortcutOn("autcachehh") && ShortcutOn("tombportalcache") && ShortcutOn("tombadjskip");
                bool off = !ShortcutOn("tombfogactor") && !ShortcutOn("tombfogalloc") && !ShortcutOn("autcachehh") && !ShortcutOn("tombportalcache") && !ShortcutOn("tombadjskip");
                int err = c[kTfcActErr] + c[kTfcAllocErr] + c[kTfcAutErr] + c[kTfcPortErr] + c[kTfcAdjErr];
                string line = "tombfogcache result (switches " + (on ? "on" : off ? "off" : "mixed") + "): tombfogactor would 41221=" + c[kTfcActWould] + ", fixed 41220=" + c[kTfcActFixed]
                    + "; tombfogalloc would 41224=" + c[kTfcAllocWould] + ", fixed 41223=" + c[kTfcAllocServed]
                    + "; autcachehh would 41227=" + c[kTfcAutWould] + ", fixed 41226=" + c[kTfcAutServed]
                    + "; tombportalcache would 41231=" + c[kTfcPortWould] + ", fixed 41230=" + c[kTfcPortHit] + ", rebuilds 41232=" + c[kTfcPortBuild]
                    + "; tombadjskip would 41236=" + c[kTfcAdjWould] + ", fixed 41235=" + c[kTfcAdjSkip] + "; errors " + err;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "tombfogcache <run|result>";
            List<ulong> a = new List<ulong>(), b = new List<ulong>(), d = new List<ulong>();
            a.Add(1); a.Add(2); b.Add(1); b.Add(2); d.Add(2); d.Add(1);
            bool rows = TfcSameIds(a, b) && !TfcSameIds(a, d) && TfcSameIds(null, null) && !TfcSameIds(a, null) && !TfcSameIds(a, new List<ulong>())
                && TfcPortalAdds(5, 0, 0) && !TfcPortalAdds(5, 5, 0) && !TfcPortalAdds(5, 0, 5) && !TfcPortalAdds(0, 0, 0);
            return "tombfogcache check: rows=" + rows + "; kept list " + (sTfcKept != null ? sTfcKept.Count + " ids" : "none") + ", lots kept " + sTfcLots.Count
                + ", stamp " + sTfcStamp + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }
    }
}
