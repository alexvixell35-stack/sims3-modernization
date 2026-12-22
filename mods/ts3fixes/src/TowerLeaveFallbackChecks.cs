namespace Ts3Fixes
{
    // towerleavefallback harness check (docs/2809). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TowerLeaveFallbackCheck run: the rule rows of TlfAction; result: one line
        //   "towerleavefallback result (switch on|off): would 30190=, retried 30191=, walked 30192=, errors 30193="
        //   (also to ts3native.log for the queue's logRequire)
        public static object TowerLeaveFallbackCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("towerleavefallback");
            string counters = "would 30190=" + c[kTlfWould] + ", retried 30191=" + c[kTlfRetried] + ", walked 30192=" + c[kTlfWalked] + ", errors 30193=" + c[kTlfErrors];
            if (what == "result")
            {
                string line = "towerleavefallback result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "towerleavefallback <run|result>";
            bool rows = TlfAction(false, true, true, false, true, false, true) == 0   // staff/fake-meta push (callbacks): EA's own failure handling
                && TlfAction(true, false, true, false, true, false, true) == 0         // player Sim: EA unchanged
                && TlfAction(true, true, false, false, true, false, true) == 0         // left the resort lot already
                && TlfAction(true, true, true, true, true, false, true) == 0           // cancelled, not a route failure
                && TlfAction(true, true, true, false, false, false, true) == 1         // switch off: would
                && TlfAction(true, true, true, false, true, false, true) == 2          // first failure: another tower
                && TlfAction(true, true, true, false, true, false, false) == 3         // no other tower: walk off
                && TlfAction(true, true, true, false, true, true, true) == 3;          // our retry failed too: walk off
            return "towerleavefallback check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; last: " + sTlfLast + "; verdict: "
                + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; " + counters;
        }
    }
}
