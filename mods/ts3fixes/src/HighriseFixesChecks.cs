namespace Ts3Fixes
{
    // Harness checks of HighriseFixes.cs (docs/7702). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ElevatorSlotsCheck(string what) { return HrsCheck("elevatorslots", what, 66060); }
        public static object ElevatorDeleteCheck(string what) { return HrsCheck("elevatordelete", what, 66063); }
        public static object FloorNumbersCheck(string what) { return HrsCheck("floornumbers", what, 66066); }
        public static object ButlerKeepCheck(string what) { return HrsCheck("butlerkeep", what, 66069); }
        public static object HighriseMailCheck(string what) { return HrsCheck("highrisemail", what, 66072); }
        public static object ResidentDoorCheck(string what) { return HrsCheck("residentdoor", what, 66075); }

        // would / fixed / errors are three slots in a row
        static object HrsCheck(string sw, string what, int would)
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
            bool rows = HrsFree(6, new int[] { 1, 2, 3, 4 }, new bool[4]).Count == 2 && HrsFree(6, new int[] { 1, 2, 3, 4, 0 }, new bool[] { false, false, false, false, true }).Count == 0 && HrsFree(6, new int[] { 1 }, new bool[] { true }).Count == 3 && HrsFree(6, new int[] { -1 }, new bool[] { true }).Count == 6 && HrsFloor(3f) == 2 && HrsFloor(3.001f) == 2 && HrsFloor(33f) == 12 && HrsFloor(36f) == 14 && HrsFloor(4f) == 3;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
