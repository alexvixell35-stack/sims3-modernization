namespace Ts3Fixes
{
    // Harness checks of FullMoonNight.cs (docs/6702). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object FullMoonResumeCheck(string what) { return FnCheck("fullmoonresume", what, kFnResume); }
        public static object MoonEndCleanCheck(string what) { return FnCheck("moonendclean", what, kFnEnd); }
        public static object ZombiePickFitCheck(string what) { return FnCheck("zombiepickfit", what, kFnFit); }
        public static object ZombieBiteAgainCheck(string what) { return FnCheck("zombiebiteagain", what, kFnBite); }
        public static object ZombieDeathSocialsCheck(string what) { return FnCheck("zombiedeathsocials", what, kFnDeath); }
        public static object MoonDialFxCheck(string what) { return FnCheck("moondialfx", what, kFnDial); }

        // would / fixed / errors are three slots in a row
        static object FnCheck(string sw, string what, int would)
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
            bool rows = FnSinceSunset(22f, 20f) == 2f && FnSinceSunset(3f, 20f) == 7f && FnSinceSunset(20f, 20f) == 0f
                && FnDying(true, false) && !FnDying(true, true) && !FnDying(false, false);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
