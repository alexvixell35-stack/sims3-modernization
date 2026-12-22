namespace Ts3Fixes
{
    // resortmenurefresh harness check (docs/2801). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ResortMenuRefreshCheck run: the rule rows (skip only for the same manager, frame, tick and task, never with a NaN price).
        //   result  one line "resortmenurefresh result (switch on|off): saved 30110=, would 30111=, errors 30112=" (also to
        //           ts3native.log for the queue's logRequire)
        public static object ResortMenuRefreshCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("resortmenurefresh");
            string counters = "saved 30110=" + c[kRmrSaved] + ", would 30111=" + c[kRmrWould] + ", errors 30112=" + c[kRmrErrors];
            if (what == "result")
            {
                string line = "resortmenurefresh result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "resortmenurefresh <run|result>";
            bool rows = RmrRepeat(true, true, true, true, false) && !RmrRepeat(true, true, true, true, true) && !RmrRepeat(false, true, true, true, false)
                && !RmrRepeat(true, false, true, true, false) && !RmrRepeat(true, true, false, true, false) && !RmrRepeat(true, true, true, false, false);
            return "resortmenurefresh check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; menu depth " + sRmrDepth + "; verdict: "
                + (!rows || sRmrDepth != 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
