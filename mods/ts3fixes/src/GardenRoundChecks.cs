namespace Ts3Fixes
{
    // Harness checks of GardenRound.cs (docs/10100). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ForbiddenkeepCheck(string what) { return GrnCheck("forbiddenkeep", what, kGrnFruit); }
        public static object TendanyplantCheck(string what) { return GrnCheck("tendanyplant", what, kGrnAny); }
        public static object TendorderCheck(string what) { return GrnCheck("tendorder", what, kGrnOrder); }

        // would / fixed / errors are three slots in a row
        static object GrnCheck(string sw, string what, int would)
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
            bool rows = GrnBefore(false, 2, 9f, true, 0, 1f) && GrnBefore(false, 0, 9f, false, 1, 1f) && !GrnBefore(false, 0, 9f, false, 0, 1f) && GrnTier(true, true) == 0 && GrnTier(false, true) == 1 && GrnTier(true, false) == 2
                && GrnWorse(true, 90f, 9f, false, -50f, 1f) && GrnWorse(false, -80f, 9f, false, -50f, 1f) && GrnWorse(false, 0f, 1f, false, 0f, 2f) && GrnMayPick(true, true, false) && !GrnMayPick(true, true, true) && !GrnMayPick(false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
