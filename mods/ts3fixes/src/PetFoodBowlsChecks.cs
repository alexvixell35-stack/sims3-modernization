namespace Ts3Fixes
{
    // Harness checks of PetFoodBowls.cs (docs/12257). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CatstealshareCheck(string what) { return PfdCheck("catstealshare", what, kPfdSteal); }
        public static object GourmetusedCheck(string what) { return PfdCheck("gourmetused", what, kPfdUsed); }
        public static object BabybowlagainCheck(string what) { return PfdCheck("babybowlagain", what, kPfdBowl); }
        public static object TipgoneCheck(string what) { return PfdCheck("tipgone", what, kPfdTip); }

        // would / fixed / errors are three slots in a row
        static object PfdCheck(string sw, string what, int would)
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
            bool rows = PfdUnits(1f, 20f, 20) == 1 && PfdUnits(0.5f, 20f, 20) == 0 && PfdUnits(50f, 20f, 20) == 20 && PfdUnits(-1f, 20f, 20) == 0
                && PfdFed(-80f, 100f, 0, 20) == -80f && PfdFed(0f, 100f, 5, 20) == 25f && PfdFed(-80f, 100f, 20, 20) == 20f && PfdFed(50f, 100f, 20, 20) == 100f
                && PfdNoTip(true, false) && !PfdNoTip(true, true) && !PfdNoTip(false, false)
                && PfdFeeds(true, true, false, false, true, false) && !PfdFeeds(true, true, true, false, true, false) && !PfdFeeds(true, true, false, true, true, false)
                && !PfdFeeds(true, false, false, false, true, false) && !PfdFeeds(true, true, false, false, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
