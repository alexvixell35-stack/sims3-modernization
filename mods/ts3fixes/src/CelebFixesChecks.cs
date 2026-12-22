namespace Ts3Fixes
{
    // Harness checks of CelebFixes.cs (docs/7900). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object AutographloadCheck(string what) { return LncCheck("autographload", what, kLncLoad); }
        public static object PostloadeachCheck(string what) { return LncCheck("postloadeach", what, kLncEach); }
        public static object PaparazziretryCheck(string what) { return LncCheck("paparazziretry", what, kLncRetry); }
        public static object PaparazzicalledCheck(string what) { return LncCheck("paparazzicalled", what, kLncCalled); }
        public static object DisgracesidesCheck(string what) { return LncCheck("disgracesides", what, kLncSides); }
        public static object AutographreleaseCheck(string what) { return LncCheck("autographrelease", what, kLncRelease); }
        public static object AutographfansonlyCheck(string what) { return LncCheck("autographfansonly", what, kLncFans); }
        public static object AudiencehumanCheck(string what) { return LncCheck("audiencehuman", what, kLncHuman); }
        public static object FilmextracountCheck(string what) { return LncCheck("filmextracount", what, kLncFilm); }
        public static object StarmapsellCheck(string what) { return LncCheck("starmapsell", what, kLncMap); }
        public static object BrollyieldCheck(string what) { return LncCheck("brollyield", what, kLncBroll); }
        public static object CelebfriendreactCheck(string what) { return LncCheck("celebfriendreact", what, kLncFriend); }
        public static object FreegifthomeCheck(string what) { return LncCheck("freegifthome", what, kLncGift); }
        public static object GossipnotraitCheck(string what) { return LncCheck("gossipnotrait", what, kLncGossip); }

        // would / fixed / errors are three slots in a row
        static object LncCheck(string sw, string what, int would)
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
            bool rows = LncCrowdOk(true, false) && !LncCrowdOk(false, false) && !LncCrowdOk(true, true) && LncExtras(5, 2, 1) == 2 && LncExtras(5, 2, -3) == 3 && LncExtras(1, 2, 1) == 0 && LncForget(1, false, false) && !LncForget(0, false, false) && !LncForget(1, true, false) && !LncForget(1, false, true);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
