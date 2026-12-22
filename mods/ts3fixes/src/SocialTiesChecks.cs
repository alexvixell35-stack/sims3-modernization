namespace Ts3Fixes
{
    // Harness checks of SocialTies.cs (docs/10202). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object RomanceingroupCheck(string what) { return StxCheck("romanceingroup", what, kStxGroup); }
        public static object BurglarfreecopCheck(string what) { return StxCheck("burglarfreecop", what, kStxCop); }
        public static object DivorcewitnessCheck(string what) { return StxCheck("divorcewitness", what, kStxWitness); }
        public static object AskbreakupabroadCheck(string what) { return StxCheck("askbreakupabroad", what, kStxAbroad); }
        public static object DramaticpartnerCheck(string what) { return StxCheck("dramaticpartner", what, kStxTurn); }
        public static object AlmamaternoneCheck(string what) { return StxCheck("almamaternone", what, kStxSchool); }

        // would / fixed / errors are three slots in a row
        static object StxCheck(string sw, string what, int would)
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
            bool rows = StxFeels(true, -100f, 30f) && StxFeels(false, 31f, 30f) && !StxFeels(false, 30f, 30f) && StxNoSchool("", null) && !StxNoSchool("a", "") && !StxNoSchool("a", "a");
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
