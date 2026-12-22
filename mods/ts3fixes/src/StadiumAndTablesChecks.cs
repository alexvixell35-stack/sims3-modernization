namespace Ts3Fixes
{
    // Harness checks of StadiumAndTables.cs (docs/11702). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CampusgameCheck(string what) { return GstCheck("campusgame", what, kGstGame); }
        public static object CampussoundCheck(string what) { return GstCheck("campussound", what, kGstSound); }
        public static object ConcertopenCheck(string what) { return GstCheck("concertopen", what, kGstConcert); }
        public static object JuicepongwinCheck(string what) { return GstCheck("juicepongwin", what, kGstPong); }
        public static object ArcadetablefxCheck(string what) { return GstCheck("arcadetablefx", what, kGstFx); }
        public static object ArcadetabletimeCheck(string what) { return GstCheck("arcadetabletime", what, kGstTime); }
        public static object PoolblockedCheck(string what) { return GstCheck("poolblocked", what, kGstBall); }
        public static object PoolrefusedCheck(string what) { return GstCheck("poolrefused", what, kGstRefused); }

        // would / fixed / errors are three slots in a row
        static object GstCheck(string sw, string what, int would)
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
            bool rows = GstOpen(true, false, false, false) && GstOpen(true, true, true, false) && GstOpen(true, true, false, true) && !GstOpen(true, true, false, false) && !GstOpen(false, true, true, true) && !GstNoise(false, false) && GstNoise(true, false) && GstNoise(false, true) && GstGivesUp(true, 3, false) && !GstGivesUp(true, 2, false) && !GstGivesUp(false, 3, false) && !GstGivesUp(true, 3, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
