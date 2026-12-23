namespace Ts3Fixes
{
    // Harness checks of Births.cs (docs/12282). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BirthleftfollowerCheck(string what) { return BrtCheck("birthleftfollower", what, kBrtLeft); }
        public static object PregdadbackCheck(string what) { return BrtCheck("pregdadback", what, kBrtDad); }
        public static object TrasheatcancelCheck(string what) { return BrtCheck("trasheatcancel", what, kBrtEat); }

        // would / fixed / errors are three slots in a row
        static object BrtCheck(string sw, string what, int would)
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
            bool rows = BrtThere(true, true, true, true, false) && BrtThere(false, true, true, true, false) && BrtThere(true, true, false, false, false) && BrtThere(true, false, false, false, true)
                && !BrtThere(false, false, false, false, false) && !BrtThere(false, true, false, false, false) && !BrtThere(true, true, true, false, false) && !BrtThere(true, true, true, true, true) && !BrtThere(false, false, false, true, false)
                && BrtTaken(true, false, 0f, 30f) && !BrtTaken(false, false, 0f, 30f) && !BrtTaken(false, true, 29f, 30f) && BrtTaken(false, true, 30f, 30f)
                && BrtStopped(100f, 101f, 10f, false) && !BrtStopped(100f, 111f, 10f, false) && !BrtStopped(100f, 101f, 10f, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
