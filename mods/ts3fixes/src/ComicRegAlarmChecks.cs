namespace Ts3Fixes
{
    // comicregalarm harness check (docs/5401). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ComicRegAlarmCheck run: the decision rows, the reflection handles, live registers and magic-hour alarms.
        // result  one line "comicregalarm result (switch on|off): would 46010=, fixed 46011=, last 46013=, removed 46014=, errors 46012="
        //         (also to ts3native.log for the queue's logRequire)
        public static object ComicRegAlarmCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("comicregalarm");
            string counters = "would 46010=" + c[kCraWould] + ", fixed 46011=" + c[kCraFixed] + ", last 46013=" + c[kCraLast]
                + ", removed 46014=" + c[kCraRemovedN] + ", errors 46012=" + c[kCraErrors];
            if (what == "result")
            {
                string line = "comicregalarm result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "comicregalarm <run|result>";
            bool rows = CraRemoveAtStart(true, 1) && !CraRemoveAtStart(false, 1) && !CraRemoveAtStart(true, 0)
                && CraRemoveAtDispose(true, true, 0, 1) && !CraRemoveAtDispose(true, true, 1, 1) && !CraRemoveAtDispose(true, false, 0, 1)
                && !CraRemoveAtDispose(false, true, 0, 1);
            bool members = sCraCallback != null && sCraTimers != null;
            int regs = CraOthers(null), alarms = members ? CraLive().Count : -1;
            string verdict = !rows || !members ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "comicregalarm check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", members=" + members + "; live: " + regs
                + " comic registers, " + alarms + " magic-hour alarms; verdict: " + verdict + "; " + counters;
        }
    }
}
