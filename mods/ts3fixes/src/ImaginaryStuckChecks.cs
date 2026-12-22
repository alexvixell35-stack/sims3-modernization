namespace Ts3Fixes
{
    // Harness checks of ImaginaryStuck.cs (docs/7302). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ImfrRealWaitCheck(string what) { return ImsCheck("imfrrealwait", what, kImsReal); }
        public static object ImfrDollKeepCheck(string what) { return ImsCheck("imfrdollkeep", what, kImsKeep); }
        public static object ImfrLiveFailCheck(string what) { return ImsCheck("imfrlivefail", what, kImsFail); }
        public static object ImfrDollOutCheck(string what) { return ImsCheck("imfrdollout", what, kImsOut); }
        public static object CleanupBaseCheck(string what) { return ImsCheck("cleanupbase", what, kImsBase); }

        // would / fixed / errors are three slots in a row
        static object ImsCheck(string sw, string what, int would)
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
            bool rows = ImsRealRows() && ImsPutOut(true, true, true, true, true) && !ImsPutOut(true, false, true, true, true) && !ImsPutOut(true, true, false, true, true) && !ImsPutOut(false, true, true, true, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
