namespace Ts3Fixes
{
    // trafficguard harness check (docs/2742). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TrafficGuardCheck run: the rule rows (a null answer stays null with the switch off; the task rethrows with the
        //   switch off) and the live state (the empty parking made or not, its spot array null).
        //   result  one line "trafficguard result (switch on|off): would 29921=<n>, fixed 29920=<n>, replaced 29923=<n>,
        //           task would 29924=<n>, task restarts 29925=<n>, errors 29922=<n>", also to ts3native.log
        public static object TrafficGuardCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("trafficguard");
            if (what == "result")
            {
                string line = "trafficguard result (switch " + (on ? "on" : "off") + "): would 29921=" + c[kTfgWould] + ", fixed 29920=" + c[kTfgSpot] + ", replaced 29923=" + c[kTfgNull]
                    + ", task would 29924=" + c[kTfgTaskWould] + ", task restarts 29925=" + c[kTfgTaskRestart] + ", errors 29922=" + c[kTfgErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "trafficguard <run|result>";
            bool rows = TfgNullAnswer(false, true) == 0 && TfgNullAnswer(true, false) == 0 && TfgNullAnswer(true, true) == 1
                && TfgTaskAfterThrow(false) == 0 && TfgTaskAfterThrow(true) == 1 && !TfgIsEmpty(null) && !TfgIsEmpty(new object());
            bool emptyOk = sTfgEmpty == null || (sTfgSpots != null && sTfgSpots.GetValue(sTfgEmpty) == null);
            string verdict = !rows || !emptyOk || sTfgSpots == null ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "trafficguard check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: empty parking " + (sTfgEmpty == null ? "not made yet" : "made") + ", spot-less " + emptyOk
                + "; verdict: " + verdict + "; fixed 29920=" + c[kTfgSpot] + ", would 29921=" + c[kTfgWould] + ", errors 29922=" + c[kTfgErrors] + ", replaced 29923=" + c[kTfgNull]
                + ", task would 29924=" + c[kTfgTaskWould] + ", task restarts 29925=" + c[kTfgTaskRestart];
        }
    }
}
