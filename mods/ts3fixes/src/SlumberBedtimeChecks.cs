namespace Ts3Fixes
{
    // slumberbedtime harness check (docs/2541). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SlumberBedtimeCheck run: rows for the bedtime minutes (EA's tunables 22 / 7): 20:00 -> 120 either way, 23:00 -> 0
        //   either way, 00:30 -> 1290 off and 0 on, 07:30 -> 870 either way. result: counters 13410-13411.
        public static object SlumberBedtimeCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "slumberbedtime: moved to now 13410=" + c[13410] + ", errors 13411=" + c[13411];
            if (what == "result") return counters;
            if (what != "run") return "slumberbedtime <run|result>";
            bool on = ShortcutOn("slumberbedtime");
            bool rows = SbtMinutes(20, 0, 22, 7, true) == 120f && SbtMinutes(23, 0, 22, 7, true) == 0f && SbtMinutes(23, 0, 22, 7, false) == 0f
                && SbtMinutes(0, 30, 22, 7, false) == 1290f && SbtMinutes(0, 30, 22, 7, true) == 0f && SbtMinutes(7, 30, 22, 7, true) == 870f;
            string tun = sSbtSleep != null && sSbtHome != null ? sSbtSleep.GetValue(null) + "/" + sSbtHome.GetValue(null) : "missing";
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "slumberbedtime check (switch " + (on ? "on" : "off") + ", kHourForSleep/kHourToGoHome " + tun + "): rows=" + rows + "; verdict: " + verdict + "; " + counters;
        }
    }
}
