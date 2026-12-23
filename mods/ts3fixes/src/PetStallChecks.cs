namespace Ts3Fixes
{
    // Harness checks of PetStall.cs (docs/11001). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object StallsleeperCheck(string what) { return PstCheck("stallsleeper", what, kPstClean); }
        public static object StallcleanfirstCheck(string what) { return PstCheck("stallcleanfirst", what, kPstLead); }
        public static object FoalstallhungryCheck(string what) { return PstCheck("foalstallhungry", what, kPstFoal); }

        // would / fixed / errors are three slots in a row
        static object PstCheck(string sw, string what, int would)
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
            bool rows = PstLater(true, true, true, false) && PstLater(true, true, false, true) && !PstLater(true, true, false, false) && !PstLater(true, false, true, true) && !PstLater(false, true, true, true) && PstRefuses(true, false) && !PstRefuses(true, true) && !PstRefuses(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
