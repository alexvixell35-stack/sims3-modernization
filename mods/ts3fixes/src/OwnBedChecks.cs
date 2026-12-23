namespace Ts3Fixes
{
    // Harness checks of OwnBed.cs (docs/9901). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OwnbedsideCheck(string what) { return ObsCheck("ownbedside", what, kObsSide); }
        public static object OtherownerbedCheck(string what) { return ObsCheck("otherownerbed", what, kObsOther); }
        public static object BorrowbedCheck(string what) { return ObsCheck("borrowbed", what, kObsBorrow); }
        public static object LastnightbedCheck(string what) { return ObsCheck("lastnightbed", what, kObsLast); }

        // would / fixed / errors are three slots in a row
        static object ObsCheck(string sw, string what, int would)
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
            bool rows = ObsFactor(true, false, false, false, 0.9f, 1f, 0.2f) == 1f && ObsFactor(false, true, true, false, 0.9f, 1f, 0.2f) == 1f && ObsFactor(true, true, false, false, 0.5f, 1f, 0.25f) == 0.5f && ObsFactor(true, false, true, false, 0.5f, 1f, 0.25f) == 2f && ObsFactor(true, false, false, true, 0.5f, 1f, 0.25f) == 0.5f && ObsFamily(true, false) && ObsFamily(false, true) && !ObsFamily(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
