namespace Ts3Fixes
{
    // Harness checks of FriendFade.cs (docs/12000). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object LostfriendrealCheck(string what) { return FfdCheck("lostfriendreal", what, kFfdLost); }
        public static object OldfriendbestCheck(string what) { return FfdCheck("oldfriendbest", what, kFfdBest); }
        public static object BestfriendwishCheck(string what) { return FfdCheck("bestfriendwish", what, kFfdWish); }
        public static object OldfriendtopicCheck(string what) { return FfdCheck("oldfriendtopic", what, kFfdTopic); }
        public static object CoparentkeepCheck(string what) { return FfdCheck("coparentkeep", what, kFfdParent); }
        public static object InlawkeepCheck(string what) { return FfdCheck("inlawkeep", what, kFfdInLaw); }
        public static object OldflirtgoneCheck(string what) { return FfdCheck("oldflirtgone", what, kFfdFlirt); }
        public static object GenieloveendCheck(string what) { return FfdCheck("genieloveend", what, kFfdGenie); }

        // would / fixed / errors are three slots in a row
        static object FfdCheck(string sw, string what, int would)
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
            bool rows = FfdRows();
            string live = sw == "bestfriendwish" ? EpJoin(EpJoin(EpJoin(EpLive(typeof(FfdDreamGoodHook), 1), EpLive(typeof(FfdDreamInviteHook), 1)), EpLive(typeof(FfdChalGoodHook), 1)), EpLive(typeof(FfdChalInviteHook), 1)) : "";  // a hook that Patch refused shows here
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows || live.Length > 0 ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + (live.Length > 0 ? " (live path: " + live + ")" : "");
        }
    }
}
