namespace Ts3Fixes
{
    // Harness checks of EditTownMoves.cs (docs/11600). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BinsplitpocketsCheck(string what) { return EtmCheck("binsplitpockets", what, kEtmPockets); }
        public static object MergepropertiesCheck(string what) { return EtmCheck("mergeproperties", what, kEtmProps); }
        public static object MergeguardCheck(string what) { return EtmCheck("mergeguard", what, kEtmGuard); }

        // would / fixed / errors are three slots in a row
        static object EtmCheck(string sw, string what, int would)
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
            bool rows = EtmShifts(new ulong[] { 0, 5, 6, 0, 0 }, 0) && !EtmShifts(new ulong[] { 5, 0, 0, 7, 7 }, 1) && !EtmShifts(new ulong[] { 5, 6, 0, 0 }, 0) && !EtmShifts(new ulong[] { 0, 0, 7, 7 }, 0)
                && EtmTakeTheirs(true, false) && !EtmTakeTheirs(true, true) && !EtmTakeTheirs(false, false) && EtmBrokeOff(true, true) && !EtmBrokeOff(true, false) && !EtmBrokeOff(false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
