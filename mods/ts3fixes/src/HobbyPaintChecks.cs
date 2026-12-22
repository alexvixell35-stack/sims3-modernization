namespace Ts3Fixes
{
    // Harness checks of HobbyPaint.cs (docs/8202). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object Paintlevel10Check(string what) { return HpaCheck("paintlevel10", what, kHpaTen); }
        public static object PaintingartistCheck(string what) { return HpaCheck("paintingartist", what, kHpaArtist); }
        public static object GalleryswapCheck(string what) { return HpaCheck("galleryswap", what, kHpaGallery); }
        public static object StilllifelaterCheck(string what) { return HpaCheck("stilllifelater", what, kHpaStill); }
        public static object TakepaintingkeepCheck(string what) { return HpaCheck("takepaintingkeep", what, kHpaTake); }

        // would / fixed / errors are three slots in a row
        static object HpaCheck(string sw, string what, int would)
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
            bool rows = HpaMixedUp(true, 10) && !HpaMixedUp(false, 10) && !HpaMixedUp(true, 9) && !HpaMixedUp(true, 12)
                && HpaMayGo(false, false, false, true) && !HpaMayGo(true, false, false, true) && !HpaMayGo(false, true, false, true) && !HpaMayGo(false, false, true, true) && !HpaMayGo(false, false, false, false)
                && HpaCountsNow(true, true, false) && !HpaCountsNow(false, true, false) && !HpaCountsNow(true, false, false) && !HpaCountsNow(true, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
