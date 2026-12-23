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

        // After a load with a family that is awake: with the flag left over EA puts the saved speed to 1. (what "load" of the check; the log too)
        static string NgtLoadLine(bool on, GameSpeed saved, GameSpeed after)
        {
            return "autospeedswitch load (switch " + (on ? "on" : "off") + "): flag left over True, saved speed " + saved + ", after the load " + after + "; verdict: "
                + (saved == GameSpeed.Normal ? "NOBUG" : after == saved ? on ? "FIXED" : "NOBUG" : !on && after == GameSpeed.Normal ? "BROKEN" : "NOBUG");
        }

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
            if (what == "load" && would == kNgtSpeed) return sNgtLoad ?? "autospeedswitch load: no flag was left over; verdict: NOBUG";
            if (what != "run") return sw + " <run|result>";
            const GameSpeed p = GameSpeed.Pause, n = GameSpeed.Normal, t = GameSpeed.Triple;
            bool rows = would == kNgtSpeed
                ? NgtRaised(false, false, true, t, t) && !NgtRaised(false, false, false, t, t) && !NgtRaised(true, true, false, t, t) && NgtRaised(true, true, false, p, p)
                    && NgtRaised(true, true, false, p, t) && !NgtRaised(true, false, false, n, n) && !NgtRaised(false, true, false, p, t)
                    && NgtRaises(true, false, t, n, n) && NgtRaises(true, false, t, p, n) && !NgtRaises(true, false, t, p, t) && !NgtRaises(true, true, t, n, n) && !NgtRaises(false, false, t, n, n)
                    && NgtLeftOver(true, true, false) && !NgtLeftOver(true, true, true) && !NgtLeftOver(false, true, false) && !NgtLeftOver(true, false, false)
                : NgtSpares(true, false, true) && !NgtSpares(true, true, true) && !NgtSpares(true, false, false) && !NgtSpares(false, false, true);
            string live = sw == "autospeedswitch" ? EpLive(typeof(NgtSpeedHook), 1) : "";  // a hook that Patch refused shows here
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows || live.Length > 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + (live.Length > 0 ? " (live path: " + live + ")" : "");
        }
    }
}
