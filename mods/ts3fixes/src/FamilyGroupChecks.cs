namespace Ts3Fixes
{
    // Harness checks of FamilyGroup.cs (docs/12172). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object GroupkidsalongCheck(string what) { return FgrCheck("groupkidsalong", what, kFgrKids); }
        public static object LonerfamilyCheck(string what) { return FgrCheck("lonerfamily", what, kFgrLoner); }
        public static object RockwithoneCheck(string what) { return FgrCheck("rockwithone", what, kFgrRock); }
        public static object HomeworkallCheck(string what) { return FgrCheck("homeworkall", what, kFgrHome); }

        // would / fixed / errors are three slots in a row
        static object FgrCheck(string sw, string what, int would)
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
            bool rows = FgrNoGroup(true, false, 1) && !FgrNoGroup(true, false, 0) && !FgrNoGroup(true, true, 1) && !FgrNoGroup(false, false, 1) && FgrStays(false, true, 1, 5, 4) && !FgrStays(false, true, 1, 4, 4) && !FgrStays(true, true, 1, 5, 4) && !FgrStays(false, true, 0, 5, 4) && FgrRows(3) == 3 && FgrRows(0) == 1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
