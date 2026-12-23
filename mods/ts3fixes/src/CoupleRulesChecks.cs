namespace Ts3Fixes
{
    // Harness checks of CoupleRules.cs (docs/10001). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LonerspouseCheck(string what) { return CprqCheck("lonerspouse", what, kCprqLoner); }
        public static object SpousetopicCheck(string what) { return CprqCheck("spousetopic", what, kCprqTopic); }
        public static object CouplesarefriendsCheck(string what) { return CprqCheck("couplesarefriends", what, kCprqFriend); }
        public static object BetrayedchaseCheck(string what) { return CprqCheck("betrayedchase", what, kCprqChase); }
        public static object JealouswallsCheck(string what) { return CprqCheck("jealouswalls", what, kCprqWalls); }

        // would / fixed / errors are three slots in a row
        static object CprqCheck(string sw, string what, int would)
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
            bool rows = CprqNotice(true, false) && CprqNotice(false, true) && !CprqNotice(false, false) && CprqSwitch(kCprqLoner) == "lonerspouse" && CprqSwitch(kCprqTopic) == "spousetopic" && CprqSwitch(kCprqFriend) == "couplesarefriends";
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
