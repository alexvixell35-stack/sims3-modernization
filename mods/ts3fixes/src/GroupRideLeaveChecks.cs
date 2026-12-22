namespace Ts3Fixes
{
    // grouprideleave harness check (docs/2745). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // GroupRideLeaveCheck run: the rule rows (a wait that is over, a follower that walks or runs its interaction and
        //   a household follower are never taken; only an NPC follower whose route request is still untaken is) and the
        //   live state (members found, wait in sim-minutes, the last alarm's outcome).
        //   result  one line "grouprideleave result (switch on|off): would 29951=<n>, fixed 29950=<n>, armed 29953=<n>,
        //           household 29954=<n>, over 29955=<n>, errors 29952=<n>", also to ts3native.log
        public static object GroupRideLeaveCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("grouprideleave");
            if (what == "result")
            {
                string line = "grouprideleave result (switch " + (on ? "on" : "off") + "): would 29951=" + c[kGrlWould] + ", fixed 29950=" + c[kGrlFixed] + ", armed 29953=" + c[kGrlArmed]
                    + ", household 29954=" + c[kGrlHousehold] + ", over 29955=" + c[kGrlOver] + ", errors 29952=" + c[kGrlErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "grouprideleave <run|result>";
            bool rows = !GrlStillWaiting(false, true, false, 2, 0, 1) && !GrlStillWaiting(true, false, false, 2, 0, 1) && !GrlStillWaiting(true, true, true, 2, 0, 1)
                && !GrlStillWaiting(true, true, false, 1, 1, 1) && GrlStillWaiting(true, true, false, 2, 1, 1) && GrlStillWaiting(true, true, false, 1, 0, 1)
                && GrlFollower(false, true, false, false) == 0 && GrlFollower(true, false, false, false) == 0 && GrlFollower(true, true, true, false) == 0
                && GrlFollower(true, true, false, true) == 1 && GrlFollower(true, true, false, false) == 2
                && GrlBehaviorOk(0) && GrlBehaviorOk(1) && !GrlBehaviorOk(2);
            string verdict = !rows || sGrlMissing.Length > 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "grouprideleave check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: missing '" + sGrlMissing + "', wait " + GrlMinutes() + " sim-minutes, last '" + sGrlLast
                + "'; verdict: " + verdict + "; fixed 29950=" + c[kGrlFixed] + ", would 29951=" + c[kGrlWould] + ", errors 29952=" + c[kGrlErrors] + ", armed 29953=" + c[kGrlArmed];
        }
    }
}
