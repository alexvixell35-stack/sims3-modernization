namespace Ts3Fixes
{
    // Harness checks of LabStars.cs (docs/12280). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LabcoatkeepCheck(string what) { return LbsCheck("labcoatkeep", what, kLbsCoat); }
        public static object StarlistCheck(string what) { return LbsCheck("starlist", what, kLbsStars); }
        public static object GhostlookCheck(string what) { return LbsCheck("ghostlook", what, kLbsGhost); }
        public static object PotionagainCheck(string what) { return LbsCheck("potionagain", what, kLbsPotion); }
        public static object YardhostCheck(string what) { return LbsCheck("yardhost", what, kLbsYard); }

        static object LbsCheck(string sw, string what, int would)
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
            bool rows = LbsTakesCoat(1, 1, false) && LbsTakesCoat(3, 3, false) && !LbsTakesCoat(1, 0, false) && !LbsTakesCoat(0, 0, false) && !LbsTakesCoat(1, 1, true)
                && LbsDone(true, false, 0f) && !LbsDone(true, false, 0.5f) && !LbsDone(false, false, 0f) && !LbsDone(true, true, 0f)
                && LbsHosts(false, false) && !LbsHosts(true, false) && !LbsHosts(false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
