namespace Ts3Fixes
{
    // Harness checks of GenerationsSmall.cs (docs/8704). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MemorypicturefreeCheck(string what) { return GsmCheck("memorypicturefree", what, kGsmPicture); }
        public static object ToyboxrefillCheck(string what) { return GsmCheck("toyboxrefill", what, kGsmToys); }
        public static object WalkerdragCheck(string what) { return GsmCheck("walkerdrag", what, kGsmWalker); }
        public static object ToastretryCheck(string what) { return GsmCheck("toastretry", what, kGsmToast); }
        public static object StrollershareCheck(string what) { return GsmCheck("strollershare", what, kGsmStroller); }
        public static object SeesawcallwaitCheck(string what) { return GsmCheck("seesawcallwait", what, kGsmSeesaw); }
        public static object SlidepetsCheck(string what) { return GsmCheck("slidepets", what, kGsmSlide); }
        public static object WasherdragCheck(string what) { return GsmCheck("washerdrag", what, kGsmWasher); }

        // would / fixed / errors are three slots in a row
        static object GsmCheck(string sw, string what, int would)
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
            bool rows = GsmLost(true, false, false) && !GsmLost(true, true, false) && !GsmLost(true, false, true) && !GsmLost(false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
