namespace Ts3Fixes
{
    // Harness checks of FireJobs.cs (docs/8801). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object QuaketimeoutCheck(string what) { return FjbCheck("quaketimeout", what, kFjbQuake); }
        public static object FirehandoverCheck(string what) { return FjbCheck("firehandover", what, kFjbHand); }
        public static object FirejobstayCheck(string what) { return FjbCheck("firejobstay", what, kFjbStay); }
        public static object FireoffdutyCheck(string what) { return FjbCheck("fireoffduty", what, kFjbDuty); }
        public static object FirekeepalarmCheck(string what) { return FjbCheck("firekeepalarm", what, kFjbAlarm); }
        public static object QuakebuttonCheck(string what) { return FjbCheck("quakebutton", what, kFjbButton); }
        public static object FirepromoCheck(string what) { return FjbCheck("firepromo", what, kFjbPromo); }
        public static object SmashrouteCheck(string what) { return FjbCheck("smashroute", what, kFjbSmash); }
        public static object FireleaveCheck(string what) { return FjbCheck("fireleave", what, kFjbLeave); }
        public static object QuakesubCheck(string what) { return FjbCheck("quakesub", what, kFjbSub); }

        // would / fixed / errors are three slots in a row
        static object FjbCheck(string sw, string what, int would)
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
            bool rows = FjbNobody(true, false) && !FjbNobody(true, true) && !FjbNobody(false, false) && FjbGoesOn(false, 1) && !FjbGoesOn(true, 1) && !FjbGoesOn(false, 0);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
