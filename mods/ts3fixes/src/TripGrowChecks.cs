namespace Ts3Fixes
{
    // Harness checks of TripGrow.cs (docs/12248). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TripgrowwishCheck(string what) { return TgrCheck("tripgrowwish", what, kTgrWish); }
        public static object TripgrowpregCheck(string what) { return TgrCheck("tripgrowpreg", what, kTgrPreg); }
        public static object TripgrowbedCheck(string what) { return TgrCheck("tripgrowbed", what, kTgrBed); }

        // would / fixed / errors are three slots in a row
        static object TgrCheck(string sw, string what, int would)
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
            bool rows = TgrUnpack(true, false, true, true, false, false) && !TgrUnpack(false, false, true, true, false, false) && !TgrUnpack(true, true, true, true, false, false) && !TgrUnpack(true, false, false, true, false, false) && !TgrUnpack(true, false, true, false, false, false) && !TgrUnpack(true, false, true, true, true, false) && !TgrUnpack(true, false, true, true, false, true) && TgrHand(false, false, true) && !TgrHand(true, false, true) && !TgrHand(false, true, true) && !TgrHand(false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
