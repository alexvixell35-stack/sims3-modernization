namespace Ts3Fixes
{
    // Harness checks of PhotoGroup.cs (docs/11201). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object PhotogroupCheck(string what) { return PgrCheck("photogroup", what, kPgrGroup); }
        public static object PhotopetsCheck(string what) { return PgrCheck("photopets", what, kPgrPets); }

        // would / fixed / errors are three slots in a row
        static object PgrCheck(string sw, string what, int would)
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
            bool rows = PgrAllThere(0, 2, 2) && !PgrAllThere(0, 1, 2) && !PgrAllThere(0, 0, 0) && !PgrAllThere(2, 2, 2)
                && PgrStays(false, true, false, false, false) && !PgrStays(false, false, false, false, true) && !PgrStays(false, true, false, true, false) && PgrStays(false, true, true, true, false) && PgrStays(true, false, false, false, true) && !PgrStays(true, true, true, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
