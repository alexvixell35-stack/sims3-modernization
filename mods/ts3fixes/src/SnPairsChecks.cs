namespace Ts3Fixes
{
    // Harness checks of SnPairs.cs (docs/6902). Read-only.
    public static partial class Fixes
    {
        public static object PairJigSpotCheck(string what) { return SprCheck("pairjigspot", what, kSprSpot); }
        public static object BoneChatEndCheck(string what) { return SprCheck("bonechatend", what, kSprChat); }
        public static object ConventionFlagCheck(string what) { return SprCheck("conventionflag", what, kSprConvention); }

        // would / fixed / errors are three slots in a row
        static object SprCheck(string sw, string what, int would)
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
            bool rows = SprMoved(0.01f) && !SprMoved(0f) && !SprMoved(0.001f)
                && SprTurned(0.92f) && SprTurned(-1f) && !SprTurned(1f)
                && SprStale(true, false) && !SprStale(true, true) && !SprStale(false, false)
                && SprNoChat(false, false) && !SprNoChat(true, false) && !SprNoChat(false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
