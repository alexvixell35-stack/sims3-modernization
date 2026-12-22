namespace Ts3Fixes
{
    // Harness checks of FishTankFixes.cs (docs/11700). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TankstockfishCheck(string what) { return FtkCheck("tankstockfish", what, kFtkStock); }
        public static object TankdeadhungryCheck(string what) { return FtkCheck("tankdeadhungry", what, kFtkDead); }
        public static object TankfeedonceCheck(string what) { return FtkCheck("tankfeedonce", what, kFtkOnce); }
        public static object FeedallgoesonCheck(string what) { return FtkCheck("feedallgoeson", what, kFtkGo); }
        public static object BowldeadskipCheck(string what) { return FtkCheck("bowldeadskip", what, kFtkBowl); }
        public static object TankwatchendCheck(string what) { return FtkCheck("tankwatchend", what, kFtkWatch); }

        // would / fixed / errors are three slots in a row
        static object FtkCheck(string sw, string what, int would)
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
            bool rows = FtkLost(true, false, false, false) && !FtkLost(true, false, true, false) && !FtkLost(true, false, false, true) && !FtkLost(true, true, false, false) && FtkMayFeed(true, true, false) && !FtkMayFeed(false, true, false) && !FtkMayFeed(true, false, false) && !FtkMayFeed(true, true, true) && FtkGoesOn(false, false) && FtkGoesOn(true, true) && !FtkGoesOn(false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
