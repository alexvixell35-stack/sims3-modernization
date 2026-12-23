using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // Harness checks of HomeGames.cs (docs/12276). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ConsoletogetherCheck(string what) { return HgmqCheck("consoletogether", what, kHgmqConsole); }
        public static object DartsaccuseCheck(string what) { return HgmqCheck("dartsaccuse", what, kHgmqAccuse); }
        public static object DartswalkCheck(string what) { return HgmqCheck("dartswalk", what, kHgmqWalk); }
        public static object DartstieCheck(string what) { return HgmqCheck("dartstie", what, kHgmqTie); }
        public static object HorseshoewalkCheck(string what) { return HgmqCheck("horseshoewalk", what, kHgmqShoe); }

        // would / fixed / errors are three slots in a row
        static object HgmqCheck(string sw, string what, int would)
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
            bool rows = HgmqCalledOff(ExitReason.UserCanceled) && HgmqCalledOff(ExitReason.UserCanceled | ExitReason.RouteFailed) && !HgmqCalledOff(ExitReason.RouteFailed) && !HgmqCalledOff(ExitReason.None) && !HgmqCalledOff(ExitReason.ObjectStateChanged)
                && HgmqSpared(true, false, false) && HgmqSpared(true, false, true) && HgmqSpared(true, true, false) && !HgmqSpared(true, true, true) && !HgmqSpared(false, false, false)
                && HgmqGoesOn(false, true, 1) && !HgmqGoesOn(false, true, 0) && !HgmqGoesOn(true, true, 3) && !HgmqGoesOn(false, false, 1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
