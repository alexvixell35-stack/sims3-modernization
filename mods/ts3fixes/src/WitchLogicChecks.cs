namespace Ts3Fixes
{
    // Harness checks of WitchLogic.cs (docs/6301). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SpellWaitCapCheck(string what) { return WlgCheck("spellwaitcap", what, kWlgWait); }
        public static object SpellTipsCheck(string what) { return WlgCheck("spelltips", what, kWlgTips); }
        public static object FireBlastBakeCheck(string what) { return WlgCheck("fireblastbake", what, kWlgBake); }

        // would / fixed / errors are three slots in a row
        static object WlgCheck(string sw, string what, int would)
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
            bool rows = WlgGiveUp(true, true, false, false) && !WlgGiveUp(false, true, false, false) && !WlgGiveUp(true, false, false, false)
                && !WlgGiveUp(true, true, true, false) && !WlgGiveUp(true, true, false, true)
                && WlgSinges(true, false) && WlgSinges(false, true) && !WlgSinges(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
