namespace Ts3Fixes
{
    // Harness checks of GradBeds.cs (docs/12287). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MurphyhalffreeCheck(string what) { return GrbCheck("murphyhalffree", what, kGrbBed); }
        public static object GradguestgoneCheck(string what) { return GrbCheck("gradguestgone", what, kGrbGuest); }
        public static object GradsoundonceCheck(string what) { return GrbCheck("gradsoundonce", what, kGrbSound); }
        public static object MovekeeproommatesCheck(string what) { return GrbCheck("movekeeproommates", what, kGrbMove); }
        public static object HarpcolouralarmCheck(string what) { return GrbCheck("harpcolouralarm", what, kGrbHarp); }
        public static object SelfregcancelCheck(string what) { return GrbCheck("selfregcancel", what, kGrbReg); }

        // would / fixed / errors are three slots in a row
        static object GrbCheck(string sw, string what, int would)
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
            bool rows = GrbClaimLeft(false, true, false) && !GrbClaimLeft(true, true, false) && !GrbClaimLeft(false, false, false) && !GrbClaimLeft(false, true, true)
                && GrbSendHome(false, true, false) && GrbSendHome(false, false, true) && !GrbSendHome(false, false, false) && !GrbSendHome(true, true, true)
                && PlcRows();
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + (would == kGrbReg ? ", " + PlcState() : "") + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
