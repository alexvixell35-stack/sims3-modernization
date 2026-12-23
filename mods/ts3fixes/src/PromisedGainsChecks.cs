namespace Ts3Fixes
{
    // Harness checks of PromisedGains.cs (docs/12327). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SelfiegainsCheck(string what) { return PrgCheck(0, what); }
        public static object CheergainsCheck(string what) { return PrgCheck(1, what); }
        public static object StreettipgainCheck(string what) { return PrgCheck(2, what); }
        public static object CandyfeedsCheck(string what) { return PrgCheck(3, what); }
        public static object WhackwatchfunCheck(string what) { return PrgCheck(4, what); }
        public static object SkeletonwatchfunCheck(string what) { return PrgCheck(5, what); }
        public static object AdvisorgainsCheck(string what) { return PrgCheck(6, what); }
        public static object GigglesfunCheck(string what) { return PrgCheck(7, what); }
        public static object BlogphotoskillCheck(string what) { return PrgCheck(8, what); }
        public static object BioboostcostCheck(string what) { return PrgCheck(9, what); }
        public static object PlasmacostCheck(string what) { return PrgCheck(10, what); }
        public static object SalivacostCheck(string what) { return PrgCheck(11, what); }
        public static object FurnituredirtCheck(string what) { return PrgCheck(12, what); }

        static object PrgCheck(int n, string what)
        {
            int[] c = PatchCounters();
            string sw = kPrgSwitch[n];
            int would = kPrgFirst + 3 * n;
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = PrgEarned(true, false) && !PrgEarned(true, true) && !PrgEarned(false, false)
                && PrgDayOpen(-1, 0) && !PrgDayOpen(3, 3) && PrgDayOpen(3, 4);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
