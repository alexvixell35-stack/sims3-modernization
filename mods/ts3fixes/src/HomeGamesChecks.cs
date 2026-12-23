using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // Harness checks of HomeGames.cs (docs/12276). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object ConsoletogetherCheck(string what) { return HgmCheck("consoletogether", what, kHgmConsole); }
        public static object DartsaccuseCheck(string what) { return HgmCheck("dartsaccuse", what, kHgmAccuse); }
        public static object DartswalkCheck(string what) { return HgmCheck("dartswalk", what, kHgmWalk); }
        public static object DartstieCheck(string what) { return HgmCheck("dartstie", what, kHgmTie); }
        public static object HorseshoewalkCheck(string what) { return HgmCheck("horseshoewalk", what, kHgmShoe); }

        // would / fixed / errors are three slots in a row
        static object HgmCheck(string sw, string what, int would)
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
            bool rows = HgmCalledOff(ExitReason.UserCanceled) && HgmCalledOff(ExitReason.UserCanceled | ExitReason.RouteFailed) && !HgmCalledOff(ExitReason.RouteFailed) && !HgmCalledOff(ExitReason.None) && !HgmCalledOff(ExitReason.ObjectStateChanged)
                && HgmSpared(true, false, false) && HgmSpared(true, false, true) && HgmSpared(true, true, false) && !HgmSpared(true, true, true) && !HgmSpared(false, false, false)
                && HgmGoesOn(false, true, 1) && !HgmGoesOn(false, true, 0) && !HgmGoesOn(true, true, 3) && !HgmGoesOn(false, false, 1);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
