using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // Harness checks of PlumbotFixes.cs (docs/7400). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object BotShutdownCleanCheck(string what) { return PlbCheck("botshutdownclean", what, kPlbShut); }
        public static object BotLoveChipBothCheck(string what) { return PlbCheck("botlovechipboth", what, kPlbLove); }
        public static object BotChargeKeepCheck(string what) { return PlbCheck("botchargekeep", what, kPlbCharge); }
        public static object VacationBotNullCheck(string what) { return PlbCheck("vacationbotnull", what, kPlbTrip); }
        public static object BotStationInUseCheck(string what) { return PlbCheck("botstationinuse", what, kPlbUse); }
        public static object NewBotCreditCheck(string what) { return PlbCheck("newbotcredit", what, kPlbNew); }
        public static object SoldBotGoneCheck(string what) { return PlbCheck("soldbotgone", what, kPlbSold); }
        public static object ArenaHorseNewsCheck(string what) { return PlbCheck("arenahorsenews", what, kPlbNews); }

        // would / fixed / errors are three slots in a row
        static object PlbCheck(string sw, string what, int would)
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
            bool rows = PlbRomanceOk(true, true, true, true) && !PlbRomanceOk(true, true, true, false) && !PlbRomanceOk(true, true, false, true) && PlbRomanceOk(true, false, false, false) && !PlbHeldNow(null);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
