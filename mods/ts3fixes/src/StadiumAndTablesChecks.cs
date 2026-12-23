namespace Ts3Fixes
{
    // Harness checks of StadiumAndTables.cs (docs/11702). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CampusgameCheck(string what) { return GstqCheck("campusgame", what, kGstqGame); }
        public static object CampussoundCheck(string what) { return GstqCheck("campussound", what, kGstqSound); }
        public static object ConcertopenCheck(string what) { return GstqCheck("concertopen", what, kGstqConcert); }
        public static object JuicepongwinCheck(string what) { return GstqCheck("juicepongwin", what, kGstqPong); }
        public static object ArcadetablefxCheck(string what) { return GstqCheck("arcadetablefx", what, kGstqFx); }
        public static object ArcadetabletimeCheck(string what) { return GstqCheck("arcadetabletime", what, kGstqTime); }
        public static object PoolblockedCheck(string what) { return GstqCheck("poolblocked", what, kGstqBall); }
        public static object PoolrefusedCheck(string what) { return GstqCheck("poolrefused", what, kGstqRefused); }

        // would / fixed / errors are three slots in a row
        static object GstqCheck(string sw, string what, int would)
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
            bool rows = GstqOpen(true, false, false, false) && GstqOpen(true, true, true, false) && GstqOpen(true, true, false, true) && !GstqOpen(true, true, false, false) && !GstqOpen(false, true, true, true) && !GstqNoise(false, false) && GstqNoise(true, false) && GstqNoise(false, true) && GstqGivesUp(true, 3, false) && !GstqGivesUp(true, 2, false) && !GstqGivesUp(false, 3, false) && !GstqGivesUp(true, 3, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
