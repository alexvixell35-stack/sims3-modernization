namespace Ts3Fixes
{
    // Harness checks of IslandFixes.cs (docs/8302). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object IslandresorteventCheck(string what) { return IslCheck("islandresortevent", what, kIslWish); }
        public static object IslandfogfadeCheck(string what) { return IslCheck("islandfogfade", what, kIslFog); }
        public static object ChestmapfragCheck(string what) { return IslCheck("chestmapfrag", what, kIslFrag); }
        public static object ChestrefillCheck(string what) { return IslCheck("chestrefill", what, kIslChest); }

        // would / fixed / errors are three slots in a row
        static object IslCheck(string sw, string what, int would)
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
            bool rows = IslFades(false, true, true) && !IslFades(true, true, true) && !IslFades(false, false, true) && !IslFades(false, true, false)
                && IslSame(sw, sw) && !IslSame(null, null) && !IslSame(sw, "") && IslTest(kIslGrandExplorer, false, true, false) && !IslTest(kIslGrandExplorer, true, true, false)
                && !IslTest(1u, false, true, false) && !IslTest(kIslGrandExplorer, false, true, true) && !IslTest(kIslGrandExplorer, false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
