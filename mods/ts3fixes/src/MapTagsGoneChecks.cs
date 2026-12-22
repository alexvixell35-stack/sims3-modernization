namespace Ts3Fixes
{
    // Harness checks of MapTagsGone.cs (docs/10504). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object HunttagnullCheck(string what) { return MtgCheck("hunttagnull", what, kMtgHunt); }
        public static object MaptagtypegoneCheck(string what) { return MtgCheck("maptagtypegone", what, kMtgType); }
        public static object DrilltravelbackCheck(string what) { return MtgCheck("drilltravelback", what, kMtgDrill); }
        public static object PreytagnullCheck(string what) { return MtgCheck("preytagnull", what, kMtgPrey); }

        // would / fixed / errors are three slots in a row
        static object MtgCheck(string sw, string what, int would)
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
            bool rows = MtgNoTags(false, false) && MtgNoTags(true, false) && !MtgNoTags(true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
