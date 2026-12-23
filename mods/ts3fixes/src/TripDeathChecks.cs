namespace Ts3Fixes
{
    // Harness checks of TripDeath.cs (docs/12222). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TripgravehomeCheck(string what) { return TrdCheck("tripgravehome", what, kTrdGrave); }
        public static object TripwidowCheck(string what) { return TrdCheck("tripwidow", what, kTrdWidow); }
        public static object TripdeadjobCheck(string what) { return TrdCheck("tripdeadjob", what, kTrdJob); }
        public static object PeturnplaceCheck(string what) { return TrdCheck("peturnplace", what, kTrdPlace); }
        public static object PeturnhomeCheck(string what) { return TrdCheck("peturnhome", what, kTrdHome); }

        // would / fixed / errors are three slots in a row
        static object TrdCheck(string sw, string what, int would)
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
            bool rows = TrdPack(true, true, false, false) && !TrdPack(true, true, false, true) && !TrdPack(true, true, true, false) && !TrdPack(true, false, false, false) && !TrdPack(false, true, false, false) && TrdMake(true, false, true) && !TrdMake(true, true, true) && !TrdMake(false, false, true) && !TrdMake(true, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
