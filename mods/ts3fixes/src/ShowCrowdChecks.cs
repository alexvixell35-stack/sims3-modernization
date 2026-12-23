namespace Ts3Fixes
{
    // Harness checks of ShowCrowd.cs (docs/8603). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CrowdsongCheck(string what) { return ScrCheck("crowdsong", what, kScrSong); }
        public static object CrowdmimeCheck(string what) { return ScrCheck("crowdmime", what, kScrMime); }
        public static object LevitatemeterCheck(string what) { return ScrCheck("levitatemeter", what, kScrLift); }
        public static object HeckleonceCheck(string what) { return ScrCheck("heckleonce", what, kScrHeckle); }
        public static object SingerguitarCheck(string what) { return ScrCheck("singerguitar", what, kScrGuitar); }
        public static object SingagramkidsCheck(string what) { return ScrCheck("singagramkids", what, kScrGift); }
        public static object TipsjigCheck(string what) { return ScrCheck("tipsjig", what, kScrJig); }
        public static object ShowidleCheck(string what) { return ScrCheck("showidle", what, kScrIdle); }

        // would / fixed / errors are three slots in a row
        static object ScrCheck(string sw, string what, int would)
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
            bool rows = ScrSong(Sims3.SimIFace.Enums.PerformanceTricks.PerformSongWithGuitar, Sims3.SimIFace.Enums.PerformanceTricks.Rock, true) == Sims3.SimIFace.Enums.PerformanceTricks.PerformSongWithGuitar
                && ScrSong(Sims3.SimIFace.Enums.PerformanceTricks.PerformSongWithGuitar, Sims3.SimIFace.Enums.PerformanceTricks.Rock, false) == Sims3.SimIFace.Enums.PerformanceTricks.Rock
                && ScrStill(true, true, false, 1) && !ScrStill(true, true, true, 1) && !ScrStill(true, true, false, 2) && !ScrStill(true, false, false, 1) && !ScrStill(false, true, false, 0);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
