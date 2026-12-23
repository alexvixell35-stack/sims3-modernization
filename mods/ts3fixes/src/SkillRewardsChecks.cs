namespace Ts3Fixes
{
    // Harness checks of SkillRewards.cs (docs/12331). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N=" (also to
        // ts3native.log for the queue's logRequire)
        public static object AlchemistmindCheck(string what) { return SkrwCheck("alchemistmind", what, kSkrMind); }
        public static object HazmattrapsCheck(string what) { return SkrwCheck("hazmattraps", what, kSkrTraps); }
        public static object GooddreamstartCheck(string what) { return SkrwCheck("gooddreamstart", what, kSkrDream); }
        public static object BotplumberCheck(string what) { return SkrwCheck("botplumber", what, kSkrPlumber); }

        static object SkrwCheck(string sw, string what, int would)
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
            bool rows = SkrForgiven(-8, true, "PotentMelancholyPotion") && !SkrForgiven(-8, false, "PotentMelancholyPotion") && !SkrForgiven(3, true, "MinorCurePotion")
                && !SkrForgiven(-20, true, "FumingJarOfDiscordPotion") && !SkrForgiven(-200, true, "FulminatingJarOfDiscordPotion")
                && SkrStart(70f, 100f, true) == 100f && SkrStart(70f, 100f, false) == 70f && SkrStart(136f, 100f, true) == 136f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
