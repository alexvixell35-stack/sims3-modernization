namespace Ts3Fixes
{
    // Harness checks of QueuedCleanup.cs (docs/8303). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object CprqueuedCheck(string what) { return QclCheck("cprqueued", what, kQclCpr); }
        public static object CompetitionqueuedCheck(string what) { return QclCheck("competitionqueued", what, kQclComp); }
        public static object HottubqueuedCheck(string what) { return QclCheck("hottubqueued", what, kQclTub); }
        public static object TurnqueuedCheck(string what) { return QclCheck("turnqueued", what, kQclTurn); }

        // would / fixed / errors are three slots in a row
        static object QclCheck(string sw, string what, int would)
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
            bool rows = QclLeave(false, true) && !QclLeave(true, true) && !QclLeave(false, false)
                && QclCprTouches(false, false, false, false) && !QclCprTouches(false, false, true, false) && QclCprTouches(false, true, false, true) && !QclCprTouches(false, true, false, false) && !QclCprTouches(true, false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
