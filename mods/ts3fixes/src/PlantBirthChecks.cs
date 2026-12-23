namespace Ts3Fixes
{
    // Harness checks of PlantBirth.cs (docs/12231). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PlantbareripeCheck(string what) { return PbiCheck("plantbareripe", what, kPbiBare); }
        public static object BirthbabyshowCheck(string what) { return PbiCheck("birthbabyshow", what, kPbiBaby); }
        public static object PiefacefreshCheck(string what) { return PbiCheck("piefacefresh", what, kPbiPie); }
        public static object MushroomreviveCheck(string what) { return PbiCheck("mushroomrevive", what, kPbiShroom); }

        // would / fixed / errors are three slots in a row
        static object PbiCheck(string sw, string what, int would)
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
            bool rows = PbiBears(true, false, false) && !PbiBears(true, true, false) && !PbiBears(true, false, true) && !PbiBears(false, false, false) && PbiIsStuck(true, true, true, false, false, true) && !PbiIsStuck(true, true, true, true, false, true) && !PbiIsStuck(true, true, false, false, false, true) && !PbiIsStuck(true, true, true, false, false, false) && PbiPieStale(true, 0, false, 5) && !PbiPieStale(true, 1, true, 1) && !PbiPieStale(true, -1, false, 0) && PbiPieStale(true, 2, true, 1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
