namespace Ts3Fixes
{
    // Harness checks of SocialActs.cs (docs/10201). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SketchbookbackCheck(string what) { return SacCheck("sketchbookback", what, kSacBook); }
        public static object FetchjigroomCheck(string what) { return SacCheck("fetchjigroom", what, kSacFetch); }
        public static object BotfavfoodCheck(string what) { return SacCheck("botfavfood", what, kSacFood); }
        public static object PracticeskillCheck(string what) { return SacCheck("practiceskill", what, kSacSkill); }
        public static object DaresimsCheck(string what) { return SacCheck("daresims", what, kSacDare); }
        public static object InviteallguestsCheck(string what) { return SacCheck("inviteallguests", what, kSacInvite); }
        public static object DarerefuseCheck(string what) { return SacCheck("darerefuse", what, kSacRefuse); }
        public static object DarerantCheck(string what) { return SacCheck("darerant", what, kSacRant); }

        // would / fixed / errors are three slots in a row
        static object SacCheck(string sw, string what, int would)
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
            bool rows = SacWho(new bool[] { true, false, true }, new bool[] { false, false, true }).Count == 1 && SacWho(new bool[] { true, false, true }, new bool[] { false, false, false }).Count == 2
                && SacWho(new bool[] { false }, new bool[] { true }).Count == 0 && SacPassed(true, false, false) && SacPassed(false, true, false) && SacPassed(false, false, true) && !SacPassed(false, false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
