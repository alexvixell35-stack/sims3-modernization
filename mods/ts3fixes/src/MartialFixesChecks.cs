namespace Ts3Fixes
{
    // Harness checks of MartialFixes.cs (docs/7500). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BoardGemsCheck(string what) { return WmCheck("boardgems", what, kWmGems); }
        public static object SparWinKeepCheck(string what) { return WmCheck("sparwinkeep", what, kWmWin); }
        public static object SparWatchEndCheck(string what) { return WmCheck("sparwatchend", what, kWmAud); }
        public static object SparPregnantCheck(string what) { return WmCheck("sparpregnant", what, kWmPreg); }
        public static object BoardWatchCheck(string what) { return WmCheck("boardwatch", what, kWmLook); }
        public static object DummyTrainersCheck(string what) { return WmCheck("dummytrainers", what, kWmTwo); }
        public static object DummyCancelCheck(string what) { return WmCheck("dummycancel", what, kWmFall); }
        public static object ZenFocusKeepCheck(string what) { return WmCheck("zenfocuskeep", what, kWmZen); }
        public static object GiAgeCheck(string what) { return WmCheck("giage", what, kWmGi); }
        public static object CatacombSafeCheck(string what) { return WmCheck("catacombsafe", what, kWmTomb); }
        public static object ToyPlayRateCheck(string what) { return WmCheck("toyplayrate", what, kWmToy); }

        // would / fixed / errors are three slots in a row
        static object WmCheck(string sw, string what, int would)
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
            bool rows = WmDecided("ActorWinsMatch") && WmDecided("TargetWinsMatch") && !WmDecided("BlockX") && !WmDecided("ActorCancelledMatch") && WmAgeSet(Sims3.SimIFace.CAS.CASAgeGenderFlags.Teen) == 0 && WmAgeSet(Sims3.SimIFace.CAS.CASAgeGenderFlags.Adult) == 1 && WmAgeSet(Sims3.SimIFace.CAS.CASAgeGenderFlags.Elder) == 2 && WmAgeSet(Sims3.SimIFace.CAS.CASAgeGenderFlags.Child) == -1 && WmCoachDone(false, false) && WmCoachDone(true, true) && !WmCoachDone(true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
