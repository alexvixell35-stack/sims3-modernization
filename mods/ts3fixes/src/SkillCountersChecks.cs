namespace Ts3Fixes
{
    // Harness checks of SkillCounters.cs (docs/12161). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SkelkeycountCheck(string what) { return CntCheck("skelkeycount", what, kCntKeys); }
        public static object GigvenuesCheck(string what) { return CntCheck("gigvenues", what, kCntGig); }
        public static object MasterplanternoticeCheck(string what) { return CntCheck("masterplanternotice", what, kCntPlant); }
        public static object HorsefriendcountCheck(string what) { return CntCheck("horsefriendcount", what, kCntHorse); }

        // would / fixed / errors are three slots in a row
        static object CntCheck(string sw, string what, int would)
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
            bool rows = CntRaise(0, 1) && !CntRaise(3, 3) && !CntRaise(3, 1) && !CntRaise(0, 0) && CntDue(true, null, 0) && !CntDue(false, null, 0) && CntDue(true, new System.Collections.Generic.List<bool>(new bool[] { true, false }), 1) && !CntDue(true, new System.Collections.Generic.List<bool>(new bool[] { true, false }), 0);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
