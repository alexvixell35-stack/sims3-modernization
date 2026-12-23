namespace Ts3Fixes
{
    // Harness checks of HomeRepairs.cs (docs/12191). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ElectricianshockCheck(string what) { return HrpCheck("electricianshock", what, kHrpShock); }
        public static object BonerepairCheck(string what) { return HrpCheck("bonerepair", what, kHrpBone); }
        public static object TroughleakCheck(string what) { return HrpCheck("troughleak", what, kHrpTrough); }
        public static object BotrepaironceCheck(string what) { return HrpCheck("botrepaironce", what, kHrpBot); }
        public static object HandyselfCheck(string what) { return HrpCheck("handyself", what, kHrpHandy); }

        // would / fixed / errors are three slots in a row
        static object HrpCheck(string sw, string what, int would)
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
            bool rows = HrpExempt(true, true, false, 50, 50) && HrpExempt(true, true, true, 0, 50) && !HrpExempt(true, true, false, 49, 50) && !HrpExempt(false, true, true, 50, 50) && !HrpExempt(true, false, true, 50, 50) && HrpSpent(true, false, 4, 4) && HrpSpent(true, true, 0, 4) && !HrpSpent(true, false, 3, 4) && !HrpSpent(false, true, 9, 4) && HrpHandy(true, true, false) && !HrpHandy(false, true, false) && !HrpHandy(true, false, false) && !HrpHandy(true, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
