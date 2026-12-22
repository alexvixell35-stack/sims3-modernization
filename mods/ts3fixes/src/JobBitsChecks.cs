namespace Ts3Fixes
{
    // Harness checks of JobBits.cs (docs/9703). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ErrandtoworkCheck(string what) { return JbtCheck("errandtowork", what, kJbtErrand); }
        public static object MeetingunlockallCheck(string what) { return JbtCheck("meetingunlockall", what, kJbtMeet); }
        public static object FakesickfiredCheck(string what) { return JbtCheck("fakesickfired", what, kJbtSick); }
        public static object JobpayeventCheck(string what) { return JbtCheck("jobpayevent", what, kJbtPay); }
        public static object CasesolvedtextCheck(string what) { return JbtCheck("casesolvedtext", what, kJbtCase); }
        public static object InvestwhyCheck(string what) { return JbtCheck("investwhy", what, kJbtWhy); }
        public static object DoorlinecancelCheck(string what) { return JbtCheck("doorlinecancel", what, kJbtLine); }
        public static object DrugstextsimCheck(string what) { return JbtCheck("drugstextsim", what, kJbtDrug); }
        public static object DonatetextCheck(string what) { return JbtCheck("donatetext", what, kJbtGive); }
        public static object CareeruiskipCheck(string what) { return JbtCheck("careeruiskip", what, kJbtUi); }

        // would / fixed / errors are three slots in a row
        static object JbtCheck(string sw, string what, int would)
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
            bool rows = JbtOwn(100, 350, 50) == 200 && JbtGiveKey(true, false) == "_Female" && JbtGiveKey(false, true) == "Female" && JbtGiveKey(true, true) == "Female_Female" && JbtGiveKey(false, false) == "";
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
