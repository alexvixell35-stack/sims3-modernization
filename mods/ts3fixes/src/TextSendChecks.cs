namespace Ts3Fixes
{
    // Harness checks of TextSend.cs (docs/12275). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object AdmirertextCheck(string what) { return TxsdCheck("admirertext", what, kTxsdAdmirer); }
        public static object WoohootysentCheck(string what) { return TxsdCheck("woohootysent", what, kTxsdSent); }
        public static object WoohootyoutCheck(string what) { return TxsdCheck("woohootyout", what, kTxsdOut); }
        public static object DrawerfootprintCheck(string what) { return TxsdCheck("drawerfootprint", what, kTxsdDrawer); }
        public static object HopscotchfootprintCheck(string what) { return TxsdCheck("hopscotchfootprint", what, kTxsdCourt); }

        // would / fixed / errors are three slots in a row
        static object TxsdCheck(string sw, string what, int would)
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
            bool rows = TxsdLost("a") && !TxsdLost(null)
                && TxsdIsOut(true, false) && !TxsdIsOut(true, true) && TxsdIsOut(false, false) && TxsdIsOut(false, true)
                && TxsdShuts(true, true, false) && !TxsdShuts(true, true, true) && !TxsdShuts(true, false, false) && !TxsdShuts(false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
