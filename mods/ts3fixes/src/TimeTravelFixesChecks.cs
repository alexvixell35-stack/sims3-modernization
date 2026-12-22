namespace Ts3Fixes
{
    // Harness checks of TimeTravelFixes.cs (docs/8402). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PortalimmuneeachCheck(string what) { return TtfCheck("portalimmuneeach", what, kTtfImmune); }
        public static object EmbracingdoneCheck(string what) { return TtfCheck("embracingdone", what, kTtfEmbrace); }
        public static object StatueproxyloadCheck(string what) { return TtfCheck("statueproxyload", what, kTtfProxy); }
        public static object StatueholdergoneCheck(string what) { return TtfCheck("statueholdergone", what, kTtfHolder); }
        public static object StormjigleakCheck(string what) { return TtfCheck("stormjigleak", what, kTtfJig); }

        // would / fixed / errors are three slots in a row
        static object TtfCheck(string sw, string what, int would)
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
            bool rows = TtfSpared(true, true, true) && !TtfSpared(true, true, false) && !TtfSpared(true, false, true) && !TtfSpared(false, true, true)
                && TtfPastIt(5, 5) && !TtfPastIt(4, 5);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
