namespace Ts3Fixes
{
    // Harness checks of QueueOrders.cs (docs/9000). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object OrdersfirstCheck(string what) { return OrdCheck("ordersfirst", what, kOrdFirst); }
        public static object ProtestordersCheck(string what) { return OrdCheck("protestorders", what, kOrdProtest); }
        public static object VenueordersCheck(string what) { return OrdCheck("venueorders", what, kOrdVenue); }
        public static object GuestordersCheck(string what) { return OrdCheck("guestorders", what, kOrdGuest); }
        public static object ShowordersCheck(string what) { return OrdCheck("showorders", what, kOrdShow); }
        public static object BandordersCheck(string what) { return OrdCheck("bandorders", what, kOrdBand); }
        public static object ThiefordersCheck(string what) { return OrdCheck("thieforders", what, kOrdThief); }
        public static object MishapordersCheck(string what) { return OrdCheck("mishaporders", what, kOrdMishap); }
        public static object PetcallordersCheck(string what) { return OrdCheck("petcallorders", what, kOrdPet); }
        public static object JetpackordersCheck(string what) { return OrdCheck("jetpackorders", what, kOrdJet); }
        public static object FilmordersCheck(string what) { return OrdCheck("filmorders", what, kOrdFilm); }
        public static object EmergencyordersCheck(string what) { return OrdCheck("emergencyorders", what, kOrdEmerg); }
        public static object ExperimentstationCheck(string what) { return OrdCheck("experimentstation", what, kOrdStation); }
        public static object CapturephoneCheck(string what) { return OrdCheck("capturephone", what, kOrdPhone); }

        public static object RopesresumeCheck(string what) { return OrdCheck("ropesresume", what, kOrdRopes); }

        // would / fixed / errors are three slots in a row
        static object OrdCheck(string sw, string what, int would)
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
            bool rows = OrdPower(true, 1, false) && !OrdPower(true, 1, true) && !OrdPower(true, 0, false) && !OrdPower(false, 2, false)
                && OrdKeep(kOrdModeFirst, true, false, false) && !OrdKeep(kOrdModeFirst, true, false, true) && OrdKeep(kOrdModeEnded, true, false, true) && !OrdKeep(kOrdModeEnded, true, true, true)
                && !OrdKeep(kOrdModeFirst, false, false, false) && !OrdKeep(kOrdModeLeave, true, true, false) && OrdMustClear(7) && !OrdMustClear(4) && !OrdMustClear(6) && OrdMustClear(10)
                && OrdPick(new bool[] { true, false }, new bool[] { false, false }) == 1 && OrdPick(new bool[] { false, false }, new bool[] { true, false }) == 1 && OrdPick(new bool[] { true }, new bool[] { false }) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
