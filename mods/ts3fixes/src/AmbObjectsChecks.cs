namespace Ts3Fixes
{
    // Harness checks of AmbObjects.cs (docs/8802). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object JunkemptyCheck(string what) { return AobCheck("junkempty", what, kAobEmpty); }
        public static object JunkmessageCheck(string what) { return AobCheck("junkmessage", what, kAobText); }
        public static object ClotheshomeCheck(string what) { return AobCheck("clotheshome", what, kAobHome); }
        public static object TattoopayCheck(string what) { return AobCheck("tattoopay", what, kAobTattoo); }
        public static object HousecallloadCheck(string what) { return AobCheck("housecallload", what, kAobCall); }
        public static object ConsignlistCheck(string what) { return AobCheck("consignlist", what, kAobConsign); }
        public static object StylistweightsCheck(string what) { return AobCheck("stylistweights", what, kAobStyle); }

        // would / fixed / errors are three slots in a row
        static object AobCheck(string sw, string what, int would)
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
            bool rows = AobDigScrap(false, 2f) == 1 && AobDigScrap(true, 2f) == 3 && AobForget(0f) && !AobForget(0.5f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
