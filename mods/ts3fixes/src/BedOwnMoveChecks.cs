namespace Ts3Fixes
{
    // bedownmove / bedstartnull harness checks (docs/6002). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BedOwnMoveCheck(string what) { return BomCheck("bedownmove", what, kBomWould, kBomFixed, kBomErrors); }
        public static object BedStartNullCheck(string what) { return BomCheck("bedstartnull", what, kBsnWould, kBsnFixed, kBsnErrors); }

        static object BomCheck(string sw, string what, int would, int fixd, int err)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + fixd + "=" + c[fixd]
                    + ", errors " + err + "=" + c[err];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = BomGone(false, false, false, false, false, false) && !BomGone(true, false, false, false, true, true) && !BomGone(false, true, false, false, true, true)
                && !BomGone(false, false, true, false, true, true) && BomGone(false, false, false, true, true, false) && BomGone(false, false, false, true, false, true)
                && !BomGone(false, false, false, true, false, false) && BsnHides(true, false) && !BsnHides(true, true) && !BsnHides(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
