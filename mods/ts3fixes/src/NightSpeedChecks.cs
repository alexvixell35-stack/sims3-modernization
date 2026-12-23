using GameSpeed = Sims3.SimIFace.Gameflow.GameSpeed;

namespace Ts3Fixes
{
    // Harness checks of NightSpeed.cs (docs/12305). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object AutospeedswitchCheck(string what) { return NgtCheck("autospeedswitch", what, kNgtSpeed); }
        public static object AlarmpartnerCheck(string what) { return NgtCheck("alarmpartner", what, kNgtClock); }

        // would / fixed / errors are three slots in a row
        static object NgtCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            const GameSpeed p = GameSpeed.Pause, n = GameSpeed.Normal, t = GameSpeed.Triple;
            bool rows = would == kNgtSpeed
                ? NgtRaised(false, false, t, n, t) && !NgtRaised(false, false, t, t, t) && !NgtRaised(true, true, t, t, t) && NgtRaised(true, true, p, t, p)
                    && NgtRaised(true, true, p, p, t) && !NgtRaised(true, false, n, t, n) && !NgtRaised(false, true, p, p, t)
                    && NgtLeftOver(true, true, false) && !NgtLeftOver(true, true, true) && !NgtLeftOver(false, true, false) && !NgtLeftOver(true, false, false)
                : NgtSpares(true, false, true) && !NgtSpares(true, true, true) && !NgtSpares(true, false, false) && !NgtSpares(false, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
