namespace Ts3Fixes
{
    // Harness checks of GhostInvestigator.cs (docs/9102). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PitoolsbackCheck(string what) { return GpiCheck("pitoolsback", what, kGpiTools); }
        public static object PistationpayCheck(string what) { return GpiCheck("pistationpay", what, kGpiPay); }
        public static object SpiritreleaseCheck(string what) { return GpiCheck("spiritrelease", what, kGpiRelease); }
        public static object SpiritinsideCheck(string what) { return GpiCheck("spiritinside", what, kGpiInside); }
        public static object GhostretryCheck(string what) { return GpiCheck("ghostretry", what, kGpiGhost); }
        public static object GhostdriveCheck(string what) { return GpiCheck("ghostdrive", what, kGpiDrive); }
        public static object SpiritstayCheck(string what) { return GpiCheck("spiritstay", what, kGpiStay); }
        public static object InvestigatebarCheck(string what) { return GpiCheck("investigatebar", what, kGpiBar); }
        public static object PifamilyCheck(string what) { return GpiCheck("pifamily", what, kGpiFamily); }
        public static object TonepartnersCheck(string what) { return GpiCheck("tonepartners", what, kGpiTone); }

        // would / fixed / errors are three slots in a row
        static object GpiCheck(string sw, string what, int would)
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
            bool rows = GpiToolLost(2, 2, false) && !GpiToolLost(1, 2, false) && !GpiToolLost(2, 2, true) && GpiTooMuch(3f, 60f) > 176.9f && GpiTooMuch(3f, 60f) < 177.1f && GpiLeft(200f, 0.5f) == 100f && GpiLeft(200f, 0f) == 200f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
