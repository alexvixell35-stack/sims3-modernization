namespace Ts3Fixes
{
    // Harness checks of SnObjects.cs (docs/6901). Read-only.
    public static partial class Fixes
    {
        public static object WhackResetCheck(string what) { return SobCheck("whackreset", what, kSobWhack); }
        public static object LoopSoundResetCheck(string what) { return SobCheck("loopsoundreset", what, kSobLoop); }
        public static object PottyGainStopCheck(string what) { return SobCheck("pottygainstop", what, kSobPotty); }
        public static object MirrorMakeoverCheck(string what) { return SobCheck("mirrormakeover", what, kSobMakeover); }
        public static object MirrorGossipCheck(string what) { return SobCheck("mirrorgossip", what, kSobGossip); }
        public static object FortuneAddedCheck(string what) { return SobCheck("fortuneadded", what, kSobAdded); }
        public static object FortuneExportCheck(string what) { return SobCheck("fortuneexport", what, kSobExport); }
        public static object MoodLampOwnerlessCheck(string what) { return SobCheck("moodlampownerless", what, kSobLamp); }
        public static object CaravanGiftCheck(string what) { return SobCheck("caravangift", what, kSobGift); }

        // would / fixed / errors are three slots in a row
        static object SobCheck(string sw, string what, int would)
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
            bool rows = SobDressed(true, false) && !SobDressed(false, false) && !SobDressed(true, true)
                && SobSilent(true, false, false) && SobSilent(true, true, true) && !SobSilent(true, false, true) && !SobSilent(false, false, false)
                && SobLeftOn(true, false, true, false) && !SobLeftOn(true, true, true, false) && !SobLeftOn(true, false, true, true) && !SobLeftOn(false, false, true, false)
                && SobGift(false, false, true) == 1 && SobGift(false, false, false) == 2 && SobGift(false, true, true) == 0 && SobGift(true, false, false) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
