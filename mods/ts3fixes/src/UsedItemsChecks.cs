namespace Ts3Fixes
{
    // Harness checks of UsedItems.cs (docs/6500). Read-only.
    public static partial class Fixes
    {
        public static object FairyDustDestroyCheck(string what) { return UilCheck("fairydustdestroy", what, kFddqWould); }
        public static object FairyDustCheckCheck(string what) { return UilCheck("fairydustcheck", what, kFdcWould); }
        public static object UsedItemLeakCheck(string what) { return UilCheck("useditemleak", what, kUilWould); }

        // would / fixed / errors are three slots in a row
        static object UilCheck(string sw, string what, int would)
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
            bool rows = UilNowhere(false, false, false, false) && !UilNowhere(true, false, false, false) && !UilNowhere(false, true, false, false)
                && !UilNowhere(false, false, true, false) && !UilNowhere(false, false, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
