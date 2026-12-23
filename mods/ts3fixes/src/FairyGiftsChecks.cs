namespace Ts3Fixes
{
    // Harness checks of FairyGifts.cs (docs/6503). Read-only.
    public static partial class Fixes
    {
        public static object InnerBeautyAbortCheck(string what) { return FgiCheck("innerbeautyabort", what, kIbaWould); }
        public static object SkivviesTestCheck(string what) { return FgiCheck("skivviestest", what, kSkvWould); }
        public static object PollenPunchCheck(string what) { return FgiCheck("pollenpunch", what, kPpnWould); }

        // would / fixed / errors are three slots in a row
        static object FgiCheck(string sw, string what, int would)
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
            bool rows = IbaOpen(true, true, false) && !IbaOpen(true, true, true) && !IbaOpen(false, true, false) && !IbaOpen(true, false, false)
                && SkvRefuse(true, true) && !SkvRefuse(true, false) && !SkvRefuse(false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
