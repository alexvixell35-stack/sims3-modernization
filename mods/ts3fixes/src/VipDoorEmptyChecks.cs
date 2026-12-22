namespace Ts3Fixes
{
    // vipdoorempty harness check (docs/2806). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // VipDoorEmptyCheck run: the rule rows of VdeNull (null only for the room noted on this task, still doorless, inside
        //   the window, switch on).
        //   result  one line "vipdoorempty result (switch on|off): would 30160=, fixed 30161=, errors 30162=, invite would 30163=,
        //           invite fixed 30164=" (also to ts3native.log for the queue's logRequire)
        public static object VipDoorEmptyCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("vipdoorempty");
            string counters = "would 30160=" + c[kVdeWould] + ", fixed 30161=" + c[kVdeFixed] + ", errors 30162=" + c[kVdeErrors]
                + ", invite would 30163=" + c[kVdeInvWould] + ", invite fixed 30164=" + c[kVdeInvFixed];
            if (what == "result")
            {
                string line = "vipdoorempty result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "vipdoorempty <run|result>";
            bool rows = VdeNull(true, true, 0, 10, 100, true)
                && !VdeNull(true, true, 0, 10, 100, false)   // switch off: EA's room kept
                && !VdeNull(false, true, 0, 10, 100, true)   // not noted on this task
                && !VdeNull(true, false, 0, 10, 100, true)   // another room
                && !VdeNull(true, true, 1, 10, 100, true)    // a door came back
                && !VdeNull(true, true, 0, 101, 100, true)   // stale note
                && !VdeNull(true, true, 0, -1, 100, true);   // clock went back (load)
            return "vipdoorempty check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
