namespace Ts3Fixes
{
    // resortstaffall harness check (docs/2807). Read-only.
    public static partial class Fixes
    {
        // ResortStaffAllCheck run: the rule rows of RsaAskAgain and RsvSkip.
        //   result  one line "resortstaffall result (switch on|off, valid on|off): would 30170=, extra 30171=, desk 30172=,
        //           capped 30173=, errors 30174=, valid would 30360=, valid saved 30361=, valid errors 30362=" (also to ts3native.log)
        public static object ResortStaffAllCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("resortstaffall"), von = ShortcutOn("resortstaffallvalid");
            string counters = "would 30170=" + c[kRsaWould] + ", extra 30171=" + c[kRsaExtra] + ", desk 30172=" + c[kRsaDesk] + ", capped 30173=" + c[kRsaCapped]
                + ", errors 30174=" + c[kRsaErrors] + ", valid would 30360=" + c[kRsvWould] + ", valid saved 30361=" + c[kRsvSaved] + ", valid errors 30362=" + c[kRsvErrors];
            if (what == "result")
            {
                string line = "resortstaffall result (switch " + (on ? "on" : "off") + ", valid " + (von ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "resortstaffall <run|result>";
            bool rows = RsaAskAgain(true, true, 0, 4) && !RsaAskAgain(false, true, 0, 4) && !RsaAskAgain(true, false, 0, 4)
                && !RsaAskAgain(true, true, 4, 4) && !RsaAskAgain(true, true, kRsaMaxRounds, 1000)
                && RsvSkip(false, true, true, 5, 5, 4, 4) && RsvSkip(false, true, true, 6, 5, 3, 4) && !RsvSkip(true, true, true, 5, 5, 4, 4)
                && !RsvSkip(false, false, true, 5, 5, 4, 4) && !RsvSkip(false, true, false, 5, 5, 4, 4) && !RsvSkip(false, true, true, 4, 5, 4, 4)
                && !RsvSkip(false, true, true, 5, 5, 5, 4);
            return "resortstaffall check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
