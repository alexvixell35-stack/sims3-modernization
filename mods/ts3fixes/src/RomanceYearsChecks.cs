namespace Ts3Fixes
{
    // Harness checks of RomanceYears.cs (docs/12001). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BetrayalsavedCheck(string what) { return RyeCheck("betrayalsaved", what, kRyeSaved); }
        public static object BetrayaloverCheck(string what) { return RyeCheck("betrayalover", what, kRyeOver); }
        public static object BetrayalclockCheck(string what) { return RyeCheck("betrayalclock", what, kRyeClock); }
        public static object RomancefirstnightCheck(string what) { return RyeCheck("romancefirstnight", what, kRyeNight); }
        public static object RomancestarttripCheck(string what) { return RyeCheck("romancestarttrip", what, kRyeTrip); }
        public static object ReputationtextCheck(string what) { return RyeCheck("reputationtext", what, kRyeText); }
        public static object DatinglistCheck(string what) { return RyeCheck("datinglist", what, kRyeDates); }
        public static object GonepartnerCheck(string what) { return RyeCheck("gonepartner", what, kRyeGone); }
        public static object GonepartnerloadCheck(string what) { return RyeCheck("gonepartnerload", what, kRyeGoneLoad); }
        public static object AdmirerswitchCheck(string what) { return RyeCheck("admirerswitch", what, kRyeAdmirer); }
        public static object AdmirerreturnCheck(string what) { return RyeCheck("admirerreturn", what, kRyeAdmirerLoad); }
        public static object TeenbffpetCheck(string what) { return RyeCheck("teenbffpet", what, kRyeTeen); }
        public static object AttractivemetCheck(string what) { return RyeCheck("attractivemet", what, kRyeMet); }

        // would / fixed / errors are three slots in a row
        static object RyeCheck(string sw, string what, int would)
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
            bool rows = RyeRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
