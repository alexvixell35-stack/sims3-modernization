namespace Ts3Fixes
{
    // carrydrive harness check (docs/2744). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // CarryDriveCheck run: the rule rows (NPCs, empty hands, a carried Sim and an interaction's own vehicle are EA's;
        //   the own car is asked for only with the switch on).
        //   result  one line "carrydrive result (switch on|off): would 29941=<n>, fixed 29940=<n>, seen 29943=<n>,
        //           no car 29944=<n>, errors 29942=<n>", also to ts3native.log
        public static object CarryDriveCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("carrydrive");
            if (what == "result")
            {
                string line = "carrydrive result (switch " + (on ? "on" : "off") + "): would 29941=" + c[kCydWould] + ", fixed 29940=" + c[kCydFixed]
                    + ", seen 29943=" + c[kCydSeen] + ", no car 29944=" + c[kCydNoCar] + ", errors 29942=" + c[kCydErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "carrydrive <run|result>";
            bool rows = CydApplies(false, true, false, false) && !CydApplies(true, true, false, false) && !CydApplies(false, false, false, false)
                && !CydApplies(false, true, true, false) && !CydApplies(false, true, false, true)
                && CydPlan(false, true) == 0 && CydPlan(false, false) == 0 && CydPlan(true, false) == 1 && CydPlan(true, true) == 2;
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "carrydrive check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + verdict + "; fixed 29940=" + c[kCydFixed] + ", would 29941=" + c[kCydWould]
                + ", errors 29942=" + c[kCydErrors] + ", seen 29943=" + c[kCydSeen] + ", no car 29944=" + c[kCydNoCar];
        }
    }
}
