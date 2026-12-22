namespace Ts3Fixes
{
    // computerteardown / bubblebarstop / digsitecleanup harness checks (docs/5501). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the last-user rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ComputerTeardownCheck(string what) { return CtdCheck("computerteardown", what, kCtdWould, kCtdFixed, kCtdErrors); }
        public static object BubbleBarStopCheck(string what) { return CtdCheck("bubblebarstop", what, kBbsWould, kBbsFixed, kBbsErrors); }
        public static object DigSiteCleanupCheck(string what) { return CtdCheck("digsitecleanup", what, kDscWould, kDscFixed, kDscErrors); }

        static object CtdCheck(string sw, string what, int would, int fixd, int err)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + fixd + "=" + c[fixd]
                    + ", errors " + err + "=" + c[err] + (sw == "computerteardown" ? ", own sound only " + kCtdSound + "=" + c[kCtdSound] : "");
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = CtdLastUser(true, true, 1) && !CtdLastUser(false, true, 1) && !CtdLastUser(true, false, 1) && !CtdLastUser(true, true, 2);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
