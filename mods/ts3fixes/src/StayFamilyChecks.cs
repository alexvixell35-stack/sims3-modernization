using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // Harness checks of StayFamily.cs (docs/12240). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object StayfamilyCheck(string what) { return StfCheck("stayfamily", what, kStfStay); }
        public static object RudeasleepCheck(string what) { return StfCheck("rudeasleep", what, kStfSleep); }

        // would / fixed / errors are three slots in a row
        static object StfCheck(string sw, string what, int would)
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
            bool rows = StfSplits(VisitSituation.GuestLeaveReason.TooLate) && StfSplits(VisitSituation.GuestLeaveReason.GuestInMotiveDistress)
                && !StfSplits(VisitSituation.GuestLeaveReason.InappropriateBehavior) && !StfSplits(VisitSituation.GuestLeaveReason.AskedToLeave)
                && StfMayStay(true, false, false, false) && StfMayStay(true, true, false, true) && !StfMayStay(true, true, false, false) && !StfMayStay(false, false, false, true)
                && StfMayStay(false, false, true, true) && !StfMayStay(false, false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
