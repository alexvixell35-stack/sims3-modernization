using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // statuearrowquit harness check (docs/2103). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // StatueArrowQuitCheck run: the world-quit decision with controls, plus the live statics.
        //   off BROKEN = stale handles kept past a world quit; on FIXED = reset. Control: nothing set -> nothing done.
        //   result  counters 10104-10106
        public static object StatueArrowQuitCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "statuearrowquit: reset 10104=" + c[10104] + ", nothing to reset 10105=" + c[10105] + ", errors 10106=" + c[10106];
            if (what == "result") return counters;
            if (what != "run") return "statuearrowquit <run|result>";
            string missing = SaqMissing();
            if (missing.Length > 0) return "statuearrowquit check: members missing (" + missing + "); " + counters;
            bool on = ShortcutOn("statuearrowquit");
            bool reset = SaqReset(on, true, true, true);
            bool control = SaqReset(on, false, false, false) || SaqReset(false, true, true, true);
            bool fadeLive = (AlarmHandle)sSaqFade.GetValue(null) != AlarmHandle.kInvalidHandle;
            bool disposeLive = (AlarmHandle)sSaqDispose.GetValue(null) != AlarmHandle.kInvalidHandle;
            string verdict = control ? "UNEXPECTED" : (reset ? "FIXED" : "BROKEN");
            return "statuearrowquit check (switch " + (on ? "on" : "off") + "): stale handles reset at quit=" + reset + ", controls=" + control
                + "; live: fade handle set=" + fadeLive + ", dispose handle set=" + disposeLive + "; verdict: " + verdict + "; " + counters;
        }
    }
}
