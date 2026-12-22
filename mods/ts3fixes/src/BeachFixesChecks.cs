namespace Ts3Fixes
{
    // Harness checks of BeachFixes.cs (docs/8304). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LifeguardteencountCheck(string what) { return BeaCheck("lifeguardteencount", what, kBeaTeen); }
        public static object SlidequeueemptyCheck(string what) { return BeaCheck("slidequeueempty", what, kBeaSlide); }
        public static object FirewalkshoesCheck(string what) { return BeaCheck("firewalkshoes", what, kBeaFire); }

        // would / fixed / errors are three slots in a row
        static object BeaCheck(string sw, string what, int would)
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
            bool rows = BeaCount(true, false, true) && !BeaCount(true, true, true) && !BeaCount(true, false, false) && !BeaCount(false, false, true)
                && BeaDead(new bool[0]) == 0 && BeaDead(new bool[] { false, false }) == 2 && BeaDead(new bool[] { false, true, false }) == 1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
