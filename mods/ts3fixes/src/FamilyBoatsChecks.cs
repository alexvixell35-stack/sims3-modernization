namespace Ts3Fixes
{
    // Harness checks of FamilyBoats.cs (docs/11100). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object GohomeboatCheck(string what) { return FmbCheck("gohomeboat", what, kFmbHome); }
        public static object BoathomereturnCheck(string what) { return FmbCheck("boathomereturn", what, kFmbReturn); }
        public static object BoathomeparkCheck(string what) { return FmbCheck("boathomepark", what, kFmbPark); }
        public static object BoatreboardCheck(string what) { return FmbCheck("boatreboard", what, kFmbBoard); }
        public static object DiveboatwaitCheck(string what) { return FmbCheck("diveboatwait", what, kFmbDive); }
        public static object BoatkidshomeCheck(string what) { return FmbCheck("boatkidshome", what, kFmbKids); }
        public static object ShorehouseboatCheck(string what) { return FmbCheck("shorehouseboat", what, kFmbShore); }
        public static object NpcboatownerCheck(string what) { return FmbCheck("npcboatowner", what, kFmbOwner); }

        // would / fixed / errors are three slots in a row
        static object FmbCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2] + (would == kFmbPark ? ", no post " + kFmbNoPost + "=" + c[kFmbNoPost] : "");
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = FmbBring(true, false, false, false, false, false) && !FmbBring(false, false, false, false, false, false) && !FmbBring(true, true, false, false, false, false) && !FmbBring(true, false, true, false, false, false)
                && !FmbBring(true, false, false, true, false, false) && !FmbBring(true, false, false, false, true, false) && !FmbBring(true, false, false, false, false, true)
                && FmbMoor(true, true, false, false, false, true) && !FmbMoor(true, true, false, false, true, true) && !FmbMoor(true, true, false, false, false, false) && !FmbMoor(true, true, true, false, false, true)
                && FmbNext(true, false, true, 10f, 420f) == 0 && FmbNext(true, false, true, 421f, 420f) == 3 && FmbNext(true, false, false, 10f, 420f) == 3 && FmbNext(true, true, false, 10f, 420f) == 2 && FmbNext(true, true, true, 421f, 420f) == 0
                && FmbNext(false, false, true, 999f, 420f) == 0 && FmbNext(false, false, false, 1f, 420f) == 1
                && FmbFits(3, 1, 2, 0) && !FmbFits(3, 2, 2, 0) && FmbFits(3, 2, 2, 1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
