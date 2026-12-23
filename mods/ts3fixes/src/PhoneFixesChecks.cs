namespace Ts3Fixes
{
    // Harness checks of PhoneFixes.cs (docs/8503). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BlogtravelCheck(string what) { return PhnCheck("blogtravel", what, kPhnBlog); }
        public static object AskcooldownCheck(string what) { return PhnCheck("askcooldown", what, kPhnAsk); }
        public static object SelfphotostuckCheck(string what) { return PhnCheck("selfphotostuck", what, kPhnSelf); }
        public static object GroupsrefreshCheck(string what) { return PhnCheck("groupsrefresh", what, kPhnGroups); }

        // would / fixed / errors are three slots in a row
        static object PhnCheck(string sw, string what, int would)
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
            bool rows = PhnWrong(100L, 0L, 50L) && !PhnWrong(100L, 100L, 50L) && !PhnWrong(100L, 0L, 150L) && PhnWrong(0L, 100L, 50L) && PhnWait(150L, 100L, 120L) == 150L && PhnWait(900L, 100L, 120L) == 0L && PhnWait(0L, 100L, 120L) == 0L && PhnRenew(1, 9) && PhnRenew(0, 0) && !PhnRenew(0, 4);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
