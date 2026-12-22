namespace Ts3Fixes
{
    // Harness checks of FireRescue.cs (docs/9101). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object WindowtaskCheck(string what) { return FreCheck("windowtask", what, kFreTask); }
        public static object FirereachCheck(string what) { return FreCheck("firereach", what, kFreReach); }
        public static object FireuniformCheck(string what) { return FreCheck("fireuniform", what, kFreGear); }
        public static object GnomeplaceCheck(string what) { return FreCheck("gnomeplace", what, kFreGnome); }
        public static object JobstarsCheck(string what) { return FreCheck("jobstars", what, kFreStars); }

        // would / fixed / errors are three slots in a row
        static object FreCheck(string sw, string what, int would)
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
            bool rows = FreStars(4f, new float[] { 0.2f, 0.4f, 0.6f, 0.8f }) == 5 && FreStars(0f, new float[] { 0.2f, 0.4f, 0.6f, 0.8f }) == 1 && FreLevelWithGear(new bool[] { true, false, true, false }, 2) == 0 && FreLevelWithGear(new bool[] { false, true }, 1) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
