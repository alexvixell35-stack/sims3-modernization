namespace Ts3Fixes
{
    // Harness checks of CoffeeStand.cs (docs/12267). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BaristapaysCheck(string what) { return CfsCheck("baristapays", what, kCfsPays); }
        public static object StandemptytypeCheck(string what) { return CfsCheck("standemptytype", what, kCfsStand); }
        public static object BaristacancelCheck(string what) { return CfsCheck("baristacancel", what, kCfsCancel); }
        public static object CoffeenorecipeCheck(string what) { return CfsCheck("coffeenorecipe", what, kCfsRecipe); }

        // would / fixed / errors are three slots in a row
        static object CfsCheck(string sw, string what, int would)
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
            float[] w = CfsWeights(new float[] { 5f, 2f, 2f, 5f }, new bool[] { true, true, true, false });
            bool rows = w != null && w[0] == 5f && w[1] == 2f && w[2] == 2f && w[3] == 0f
                && CfsWeights(new float[] { 5f, 0f, 2f, 5f }, new bool[] { false, true, false, false }) == null
                && CfsPaidForNothing(false, true, true, true) && !CfsPaidForNothing(true, true, true, true) && !CfsPaidForNothing(false, false, true, true)
                && !CfsPaidForNothing(false, true, false, true) && !CfsPaidForNothing(false, true, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
