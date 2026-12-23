namespace Ts3Fixes
{
    // Harness checks of OthersOrder.cs (docs/12401). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TelescopequeuedCheck(string what) { return BkoCheck("telescopequeued", what, kBkoScope); }
        public static object PhotoboothstayCheck(string what) { return BkoCheck("photoboothstay", what, kBkoBooth); }
        public static object DominoqueuedCheck(string what) { return BkoCheck("dominoqueued", what, kBkoDomino); }
        public static object PortaluselistCheck(string what) { return BkoCheck("portaluselist", what, kBkoPortal); }
        public static object PethouselineCheck(string what) { return BkoCheck("pethouseline", what, kBkoLine); }
        public static object QueuedworkCheck(string what) { return BkoCheck("queuedwork", what, kBkoWork); }

        // would / fixed / errors are three slots in a row
        static object BkoCheck(string sw, string what, int would)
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
            bool rows = BkoLeave(false, true) && !BkoLeave(true, true) && !BkoLeave(false, false) && BkoNotInGame(false, true) && !BkoNotInGame(true, true) && !BkoNotInGame(false, false) && BkoOwnEnd(1, false) && BkoOwnEnd(0, true) && !BkoOwnEnd(0, false) && BkoKeepsPlace(false, true) && BkoKeepsPlace(true, false) && !BkoKeepsPlace(true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
