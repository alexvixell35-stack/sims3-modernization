using Sims3.Gameplay.Utilities;

namespace Ts3Fixes
{
    // statuearrowquit harness check (docs/2103). run and result are read-only; quit runs the world-quit handler once.
    public static partial class Fixes
    {
        // StatueArrowQuitCheck run: the world-quit decision with controls, plus the live statics.
        //   off BROKEN = stale handles kept past a world quit; on FIXED = reset. Control: nothing set -> nothing done.
        //   result  one line "statuearrowquit result (switch on|off): would 97940=<n>, fixed 10104=<n>, nothing 10105=<n>, errors 10106=<n>",
        //           also to ts3native.log
        //   quit    the world-quit handler once, as World.OnWorldQuitEventHandler runs it (forced repro statuearrowquit-force)
        public static object StatueArrowQuitCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "statuearrowquit: reset 10104=" + c[10104] + ", nothing to reset 10105=" + c[10105] + ", errors 10106=" + c[10106] + ", would 97940=" + c[kSaqWould];
            if (what == "result")
            {
                string line = "statuearrowquit result (switch " + (ShortcutOn("statuearrowquit") ? "on" : "off") + "): would " + kSaqWould + "=" + c[kSaqWould]
                    + ", fixed 10104=" + c[10104] + ", nothing 10105=" + c[10105] + ", errors 10106=" + c[10106];
                DiagLine(line);
                return line;
            }
            if (what == "quit") { StatueArrowQuit(); return "statuearrowquit: world-quit handler ran; " + counters; }
            if (what != "run") return "statuearrowquit <run|result|quit>";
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
