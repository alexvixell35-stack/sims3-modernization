namespace Ts3Fixes
{
    // Harness checks of OccultAtWork.cs (docs/10800). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MoonatworkCheck(string what) { return OawCheck("moonatwork", what, kOawMoon); }
        public static object LunacyatworkCheck(string what) { return OawCheck("lunacyatwork", what, kOawLunacy); }
        public static object BiteatworkCheck(string what) { return OawCheck("biteatwork", what, kOawBite); }
        public static object BotinitusatworkCheck(string what) { return OawCheck("botinitusatwork", what, kOawPlant); }
        public static object ZombiepickbusyCheck(string what) { return OawCheck("zombiepickbusy", what, kOawPick); }

        // would / fixed / errors are three slots in a row
        static object OawCheck(string sw, string what, int would)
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
            bool rows = !OawBusy(false, false, false, false, false) && OawBusy(true, false, false, false, false) && OawBusy(false, true, false, false, false) && OawBusy(false, false, true, false, false) && OawBusy(false, false, false, true, false) && OawBusy(false, false, false, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
