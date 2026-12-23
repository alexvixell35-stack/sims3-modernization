namespace Ts3Fixes
{
    // Harness checks of CoffeeStand.cs (docs/12267). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BaristapaysCheck(string what) { return CofsCheck("baristapays", what, kCofsPays); }
        public static object StandemptytypeCheck(string what) { return CofsCheck("standemptytype", what, kCofsStand); }
        public static object BaristacancelCheck(string what) { return CofsCheck("baristacancel", what, kCofsCancel); }
        public static object CoffeenorecipeCheck(string what) { return CofsCheck("coffeenorecipe", what, kCofsRecipe); }

        // would / fixed / errors are three slots in a row
        static object CofsCheck(string sw, string what, int would)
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
            float[] w = CofsWeights(new float[] { 5f, 2f, 2f, 5f }, new bool[] { true, true, true, false });
            bool rows = w != null && w[0] == 5f && w[1] == 2f && w[2] == 2f && w[3] == 0f
                && CofsWeights(new float[] { 5f, 0f, 2f, 5f }, new bool[] { false, true, false, false }) == null
                && CofsPaidForNothing(false, true, true, true) && !CofsPaidForNothing(true, true, true, true) && !CofsPaidForNothing(false, false, true, true)
                && !CofsPaidForNothing(false, true, false, true) && !CofsPaidForNothing(false, true, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
