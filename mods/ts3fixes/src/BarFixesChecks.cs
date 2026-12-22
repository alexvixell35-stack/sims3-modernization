namespace Ts3Fixes
{
    // Harness checks of BarFixes.cs (docs/7901). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SnackbowlslotCheck(string what) { return LnbCheck("snackbowlslot", what, kLnbBowl); }
        public static object UniquedrinkcooldownCheck(string what) { return LnbCheck("uniquedrinkcooldown", what, kLnbCool); }
        public static object DrinkpracticeCheck(string what) { return LnbCheck("drinkpractice", what, kLnbPractice); }
        public static object CustomdrinklookCheck(string what) { return LnbCheck("customdrinklook", what, kLnbLook); }
        public static object BartakeoverCheck(string what) { return LnbCheck("bartakeover", what, kLnbTake); }
        public static object BarrefundCheck(string what) { return LnbCheck("barrefund", what, kLnbRefund); }
        public static object BribepaidCheck(string what) { return LnbCheck("bribepaid", what, kLnbBribe); }
        public static object BarstaffstayCheck(string what) { return LnbCheck("barstaffstay", what, kLnbStaff); }
        public static object RopesstaffCheck(string what) { return LnbCheck("ropesstaff", what, kLnbRopes); }
        public static object RoundcountCheck(string what) { return LnbCheck("roundcount", what, kLnbRound); }
        public static object RopeoppfastCheck(string what) { return LnbCheck("ropeoppfast", what, kLnbOpp); }
        public static object BartableftoverCheck(string what) { return LnbCheck("bartableftover", what, kLnbTab); }

        // would / fixed / errors are three slots in a row
        static object LnbCheck(string sw, string what, int would)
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
            bool rows = LnbRoundCost(40, 5, 4) == 32 && LnbRoundCost(40, 5, 5) == 40 && LnbRoundCost(40, 0, 0) == 40 && LnbRopeService(Sims3.Gameplay.Services.ServiceType.Bartender) && LnbRopeService(Sims3.Gameplay.Services.ServiceType.Firefighter) && !LnbRopeService(Sims3.Gameplay.Services.ServiceType.Maid);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
