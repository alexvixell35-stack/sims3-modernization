namespace Ts3Fixes
{
    // Harness checks of ChallengeRewards2.cs (docs/12226). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ProgreeterCheck(string what) { return ChtCheck("progreeter", what, kChtGreet); }
        public static object FireflyallCheck(string what) { return ChtCheck("fireflyall", what, kChtAll); }
        public static object FelinefisherCheck(string what) { return ChtCheck("felinefisher", what, kChtFish); }
        public static object FireflycatchCheck(string what) { return ChtCheck("fireflycatch", what, kChtCatch); }
        public static object NeverrefuseCheck(string what) { return ChtCheck("neverrefuse", what, kChtJump); }

        // would / fixed / errors are three slots in a row
        static object ChtCheck(string sw, string what, int would)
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
            bool rows = ChtFishChance(252f, 70f) > 0.21f && ChtFishChance(252f, 70f) < 0.22f && ChtFishChance(0f, 5f) == 0f && ChtFishChance(5f, 0f) == 0f && ChtAllFound(8, 8) && !ChtAllFound(8, 7) && !ChtAllFound(0, 0) && ChtSureLow(11).Length == 11 && ChtSureLow(11)[0] > 100f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
