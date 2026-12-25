namespace Ts3Fixes
{
    // Harness checks of WeddingCakeCut.cs (docs/12400). Read-only.
    public static partial class Fixes
    {
        public static object CakecutterfirstCheck(string what) { return WckCheck("cakecutterfirst", what, kWckFirst); }
        public static object CakeretryCheck(string what) { return WckCheck("cakeretry", what, kWckRetry); }
        public static object CakepartnerstaysCheck(string what) { return WckCheck("cakepartnerstays", what, kWckStay); }
        public static object CakeslicesafterCheck(string what) { return WckCheck("cakeslicesafter", what, kWckSlices); }
        public static object CakelookatsCheck(string what) { return WckCheck("cakelookats", what, kWckLook); }
        public static object CakepartnergoneCheck(string what) { return WckCheck("cakepartnergone", what, kWckGone); }

        static object WckCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1] + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = WckLeave(true, true, 0f, 10f) && !WckLeave(false, true, 10f, 10f) && WckLeave(false, true, 20f, 10f) && WckLeave(false, false, 10f, 10f) && !WckLeave(false, false, 9f, 10f)
                && WckAgain(true, false, false) && !WckAgain(false, false, false) && !WckAgain(true, true, false) && !WckAgain(true, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
