namespace Ts3Fixes
{
    // Harness checks of FutureVehicles.cs (docs/8400). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object HoverboardlotmodeCheck(string what) { return FvhCheck("hoverboardlotmode", what, kFvhBoard); }
        public static object JetpacksocialranCheck(string what) { return FvhCheck("jetpacksocialran", what, kFvhSocial); }
        public static object SkillgainqueuedCheck(string what) { return FvhCheck("skillgainqueued", what, kFvhQueued); }
        public static object JetpackspotmemoCheck(string what) { return FvhCheck("jetpackspotmemo", what, kFvhSpot); }

        // would / fixed / errors are three slots in a row
        static object FvhCheck(string sw, string what, int would)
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
            bool rows = FvhMode(true, false, false) && FvhMode(true, true, true) && !FvhMode(true, true, false) && !FvhMode(false, false, true)
                && FvhFlew(true, true) && !FvhFlew(true, false) && !FvhFlew(false, true)
                && FvhSame(true, true, 3f) && !FvhSame(true, false, 3f) && !FvhSame(false, true, 3f) && !FvhSame(true, true, 10f);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
