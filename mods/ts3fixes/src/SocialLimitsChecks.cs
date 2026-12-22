namespace Ts3Fixes
{
    // Harness checks of SocialLimits.cs (docs/10203). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ParentfightCheck(string what) { return SlmCheck("parentfight", what, kSlmParent); }
        public static object CancelnopayCheck(string what) { return SlmCheck("cancelnopay", what, kSlmCancel); }

        // would / fixed / errors are three slots in a row
        static object SlmCheck(string sw, string what, int would)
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
            bool rows = SlmForGood("Break Up") && SlmForGood("Pro Tune Up") && !SlmForGood("Sketch You") && !SlmForGood("Kiss") && SlmRefuse(true, true, false) && !SlmRefuse(true, true, true) && !SlmRefuse(true, false, false) && !SlmRefuse(false, true, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
