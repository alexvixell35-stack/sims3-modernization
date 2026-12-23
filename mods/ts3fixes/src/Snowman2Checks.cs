namespace Ts3Fixes
{
    // Harness checks of Snowman2.cs (docs/12237). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SnowtogetherCheck(string what) { return SnwCheck("snowtogether", what, kSnwWait); }
        public static object SnowhelperCheck(string what) { return SnwCheck("snowhelper", what, kSnwHelper); }
        public static object PartychairsCheck(string what) { return SnwCheck("partychairs", what, kSnwChairs); }

        // would / fixed / errors are three slots in a row
        static object SnwCheck(string sw, string what, int would)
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
            string[] chair = new string[] { "chair" };
            bool rows = SnwWaits(true, false, 1, true, 1f, 45f) && !SnwWaits(false, false, 1, true, 1f, 45f) && !SnwWaits(true, true, 1, true, 1f, 45f) && !SnwWaits(true, false, 2, true, 1f, 45f)
                && !SnwWaits(true, false, 1, false, 1f, 45f) && !SnwWaits(true, false, 1, true, 45f, 45f)
                && SnwMissed(new string[] { "ChairDiningModern", "sofa" }, chair) && SnwMissed(new string[] { "chair", "chair" }, chair) && !SnwMissed(new string[] { "chair" }, chair)
                && !SnwMissed(new string[] { "HighChair", "", null }, chair) && !SnwMissed(new string[] { "chairLivingClub" }, new string[] { "chair", "keg" });
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
