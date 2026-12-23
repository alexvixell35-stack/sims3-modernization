namespace Ts3Fixes
{
    // Harness checks of HeldFlags.cs (docs/12335).
    public static partial class Fixes
    {
        // <Name>Check result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to ts3native.log for the
        // queue's logRequire); run: the pure rows. afterload: runs the repair that otherwise runs one Sim minute after a load.
        public static object DoorbellstuckCheck(string what) { return HflCheck("doorbellstuck", what, kHflDoor); }
        public static object IcecreamstuckCheck(string what) { return HflCheck("icecreamstuck", what, kHflIce); }
        public static object SlothackstuckCheck(string what) { return HflCheck("slothackstuck", what, kHflSlot); }
        public static object PartyhostdiedCheck(string what) { return HflCheck("partyhostdied", what, kHflParty); }

        static object HflCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "afterload") { HflAfterLoad(); return sw + " afterload done"; }
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result|afterload>";
            bool rows = HflStale(true, false, false) && !HflStale(false, false, false) && !HflStale(true, true, false) && !HflStale(true, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
