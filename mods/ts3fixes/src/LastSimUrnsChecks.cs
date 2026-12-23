namespace Ts3Fixes
{
    // Harness checks of LastSimUrns.cs (docs/12221). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LasturnkeepCheck(string what) { return UrkCheck("lasturnkeep", what, kUrkLast); }
        public static object SwurnkeepCheck(string what) { return UrkCheck("swurnkeep", what, kUrkSw); }
        public static object LastsimhomelotCheck(string what) { return UrkCheck("lastsimhomelot", what, kUrkHome); }
        public static object SwabsentkidsCheck(string what) { return UrkCheck("swabsentkids", what, kUrkAbsent); }
        public static object SwkinCheck(string what) { return UrkCheck("swkin", what, kUrkKin); }

        // would / fixed / errors are three slots in a row
        static object UrkCheck(string sw, string what, int would)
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
            bool rows = kUrkMaxFamily == 8;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
