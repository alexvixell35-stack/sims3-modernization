namespace Ts3Fixes
{
    // Harness checks of TeenNight.cs (docs/12270). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SneakcaughtlateCheck(string what) { return TntCheck("sneakcaughtlate", what, kTntLate); }
        public static object SneakwalkstuckCheck(string what) { return TntCheck("sneakwalkstuck", what, kTntWalk); }
        public static object CurfewparentworkCheck(string what) { return TntCheck("curfewparentwork", what, kTntWork); }
        public static object PoliceparentwaitCheck(string what) { return TntCheck("policeparentwait", what, kTntWait); }

        // would / fixed / errors are three slots in a row
        static object TntCheck(string sw, string what, int would)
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
            bool rows = TntLeftOver(true, false, false, true, false) && !TntLeftOver(false, false, false, true, false) && !TntLeftOver(true, true, false, true, false)
                && !TntLeftOver(true, false, true, true, false) && !TntLeftOver(true, false, false, false, false) && !TntLeftOver(true, false, false, true, true)
                && TntPick(new float[] { 40f, 60f }, new bool[] { true, false }, 100f) == 1 && TntPick(new float[] { 40f, 60f }, new bool[] { false, false }, 100f) == 0
                && TntPick(new float[] { 40f, 160f }, new bool[] { true, false }, 100f) == -1 && TntPick(new float[0], new bool[0], 100f) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
