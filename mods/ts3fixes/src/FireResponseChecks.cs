namespace Ts3Fixes
{
    // Harness checks of FireResponse.cs (docs/9100). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OwnenginedoneCheck(string what) { return FrsCheck("ownenginedone", what, kFrsEngine); }
        public static object FirewalkcrewCheck(string what) { return FrsCheck("firewalkcrew", what, kFrsWalk); }
        public static object FireretnobusyCheck(string what) { return FrsCheck("fireretnobusy", what, kFrsBusy); }
        public static object FireresendCheck(string what) { return FrsCheck("fireresend", what, kFrsSend); }
        public static object QuakereturnCheck(string what) { return FrsCheck("quakereturn", what, kFrsQuake); }
        public static object FirecrewalarmsCheck(string what) { return FrsCheck("firecrewalarms", what, kFrsAlarm); }
        public static object FireretryCheck(string what) { return FrsCheck("fireretry", what, kFrsRetry); }
        public static object FireboardwaitCheck(string what) { return FrsCheck("fireboardwait", what, kFrsBoard); }
        public static object FirestrayCheck(string what) { return FrsCheck("firestray", what, kFrsStray); }

        // would / fixed / errors are three slots in a row
        static object FrsCheck(string sw, string what, int would)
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
            bool rows = FrsEngineDone(false, false, true, true) && !FrsEngineDone(false, false, true, false) && !FrsEngineDone(false, false, false, true) && FrsEngineDone(false, true, false, false) && FrsStillOpen(true, true, 1) && !FrsStillOpen(false, true, 1) && !FrsStillOpen(true, true, 0) && FrsStillWaits(true, true, false) && !FrsStillWaits(true, true, true) && FrsIsStray(true, true, false, true, false, false) && !FrsIsStray(true, true, false, true, false, true) && !FrsIsStray(false, true, false, true, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
