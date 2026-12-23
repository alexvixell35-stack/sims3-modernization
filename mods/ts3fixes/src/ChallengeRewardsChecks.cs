namespace Ts3Fixes
{
    // Harness checks of ChallengeRewards.cs (docs/12160). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SprayerfastCheck(string what) { return ChrCheck("sprayerfast", what, kChrSpray); }
        public static object MuralmasterCheck(string what) { return ChrCheck("muralmaster", what, kChrMural); }
        public static object FreerangewaitCheck(string what) { return ChrCheck("freerangewait", what, kChrRange); }
        public static object HomingrarestCheck(string what) { return ChrCheck("homingrarest", what, kChrHoming); }

        // would / fixed / errors are three slots in a row
        static object ChrCheck(string sw, string what, int would)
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
            bool rows = ChrSprayTime(100f) > 84.9f && ChrSprayTime(100f) < 85.1f && ChrMuralChance(25f, 95f, 25f) > 0.2f && ChrMuralChance(25f, 95f, 25f) < 0.21f && ChrMuralChance(0f, 95f, 25f) == 0f && ChrMuralChance(25f, 95f, 0f) == 0f && ChrHoursLeft(24f, 24f) == 0 && ChrHoursLeft(24f, 23.9f) == 1 && ChrHoursLeft(24f, 12f) == 12 && ChrProjects(10, 20) == 30;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
