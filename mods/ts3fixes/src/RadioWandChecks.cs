namespace Ts3Fixes
{
    // Harness checks of RadioWand.cs (docs/11802). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RadiointerviewCheck(string what) { return RwdCheck("radiointerview", what, kRwdTalk); }
        public static object ConvertputbackCheck(string what) { return RwdCheck("convertputback", what, kRwdBack); }
        public static object RemoteviewvalidCheck(string what) { return RwdCheck("remoteviewvalid", what, kRwdView); }
        public static object PoolbarlightCheck(string what) { return RwdCheck("poolbarlight", what, kRwdLight); }

        // would / fixed / errors are three slots in a row
        static object RwdCheck(string sw, string what, int would)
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
            bool rows = RwdFame(20f, 9f) == 29f && RwdFame(95f, 9f) == 100f && RwdMaySee(false, false, false, false) && !RwdMaySee(true, false, false, false) && !RwdMaySee(false, true, false, false) && !RwdMaySee(false, false, true, false) && !RwdMaySee(false, false, false, true) && RwdKeepLight(true, true) && !RwdKeepLight(false, true) && !RwdKeepLight(true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
