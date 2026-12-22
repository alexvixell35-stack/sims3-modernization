namespace Ts3Fixes
{
    // Harness checks of SchoolDaysOff.cs (docs/11203). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SnownobusCheck(string what) { return SdoCheck("snownobus", what, kSdoBus); }
        public static object ClubdayoffCheck(string what) { return SdoCheck("clubdayoff", what, kSdoClub); }
        public static object LatejobcurfewCheck(string what) { return SdoCheck("latejobcurfew", what, kSdoLate); }

        // would / fixed / errors are three slots in a row
        static object SdoCheck(string sw, string what, int would)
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
            bool rows = SdoBusy(true, false, 1f, 20f, 1f) && SdoBusy(false, true, 1f, 20f, 1f) && SdoBusy(false, false, 0.2f, 23.5f, 1f) && !SdoBusy(false, false, 1f, 23.5f, 1f) && !SdoBusy(false, false, 1f, 20f, 1f) && !SdoBusy(false, false, 22.9f, 23f, 1f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
