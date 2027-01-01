using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // Harness checks of ResortStaffing.cs (docs/9801). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ResortuniformheirCheck(string what) { return ZcsCheck("resortuniformheir", what, kZcsHeir); }
        public static object ResortuniformorderCheck(string what) { return ZcsCheck("resortuniformorder", what, kZcsDress); }
        public static object ResortfirstclerkCheck(string what) { return ZcsCheck("resortfirstclerk", what, kZcsFirst); }
        public static object ResortcrewleaveCheck(string what) { return ZcsCheck("resortcrewleave", what, kZcsLeave); }
        public static object ResortstandownerCheck(string what) { return ZcsCheck("resortstandowner", what, kZcsStand); }
        public static object ResortstandfoodCheck(string what) { return ZcsCheck("resortstandfood", what, kZcsFood); }

        // would / fixed / errors are three slots in a row
        static object ZcsCheck(string sw, string what, int would)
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
            bool rows = ZcsKeeps(0UL, 5UL, true, true) && !ZcsKeeps(7UL, 5UL, true, true) && !ZcsKeeps(0UL, 0UL, true, true) && !ZcsKeeps(0UL, 5UL, false, true) && !ZcsKeeps(0UL, 5UL, true, false) && ZcsPlayers(false, true, true, false) && !ZcsPlayers(false, false, false, false) && ZcsPlayers(false, false, true, false) && !ZcsPlayers(false, false, true, true) && !ZcsPlayers(true, false, true, false)
                && ZcsBack(true, false, 0) && !ZcsBack(true, true, 0) && !ZcsBack(true, false, 1) && !ZcsBack(false, false, 0)
                && !ZcsCancelled(true, ExitReason.HigherPriorityNext, false) && ZcsCancelled(true, ExitReason.HigherPriorityNext, true) && ZcsCancelled(true, ExitReason.UserCanceled, false) && !ZcsCancelled(false, ExitReason.None, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
