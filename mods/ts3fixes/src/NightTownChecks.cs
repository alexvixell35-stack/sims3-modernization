namespace Ts3Fixes
{
    // Harness checks of NightTown.cs (docs/11501). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object NpcgrouphomeCheck(string what) { return NtnCheck("npcgrouphome", what, kNtnGroup); }
        public static object NightlifestayCheck(string what) { return NtnCheck("nightlifestay", what, kNtnStay); }

        // would / fixed / errors are three slots in a row
        static object NtnCheck(string sw, string what, int would)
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
            bool rows = NtnGroupEnds(true, false, false, true, 9, 1) == 0 && NtnGroupEnds(false, false, false, false, 0, 0) == kNtnApart && NtnGroupEnds(false, true, true, false, 0, 0) == kNtnHome && NtnGroupEnds(false, true, false, true, 0, 5) == kNtnClosed
                && NtnGroupEnds(false, true, false, false, 3, 2) == kNtnLong && NtnGroupEnds(false, true, false, false, 1, 2) == 0 && NtnGroupEnds(false, true, false, false, 9, 0) == 0
                && NtnShiftDay(23, 7, 6, 9) == 1 && NtnShiftDay(1, 5, 6, 9) == 0 && NtnShiftDay(14, 7, 21, 0) == 1 && NtnNight(true, true, 17, 4) && !NtnNight(true, true, 8, 20) && !NtnNight(false, true, 17, 4) && !NtnNight(true, false, 0, 0)
                && NtnVisitOn(1, 3, 99, 4) && !NtnVisitOn(3, 3, 99, 4) && !NtnVisitOn(1, 3, 4, 4) && !NtnVisitOn(0, 0, 99, 4)
                && NtnPushFor(1, 3000, true, false, false) == 3000 && NtnPushFor(3001, 3000, true, false, false) == 0 && NtnPushFor(3001, 3000, true, false, true) == -3000 && NtnPushFor(1, 3000, true, false, true) == 0
                && NtnPushFor(1, 3000, false, false, false) == 0 && NtnPushFor(3001, 3000, true, true, true) == 0;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
