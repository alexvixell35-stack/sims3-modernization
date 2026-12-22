namespace Ts3Fixes
{
    // Harness checks of ImaginaryRules.cs (docs/7303). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ImfrMissedAgeCheck(string what) { return ImoCheck("imfrmissedage", what, kImoAge); }
        public static object ImfrOrphanCheck(string what) { return ImoCheck("imfrorphan", what, kImoOrphan); }
        public static object ImfrRarePlantsCheck(string what) { return ImoCheck("imfrrareplants", what, kImoPlant); }
        public static object ImfrWarpRoomCheck(string what) { return ImoCheck("imfrwarproom", what, kImoWarp); }

        // would / fixed / errors are three slots in a row
        static object ImoCheck(string sw, string what, int would)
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
            bool rows = ImoMissed(1, false, true, 30f, 30f) == 2 && ImoMissed(1, false, true, 29f, 30f) == 4 && ImoMissed(1, false, false, 90f, 30f) == 4 && ImoMissed(1, true, false, 90f, 30f) == 1 && ImoMissed(2, false, true, 90f, 30f) == 2 && ImoMissed(4, false, true, 90f, 30f) == 4 && ImoOrphan(false, true, false, false) && ImoOrphan(false, false, true, false) && !ImoOrphan(true, true, true, false) && !ImoOrphan(false, true, true, true) && !ImoOrphan(false, false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
