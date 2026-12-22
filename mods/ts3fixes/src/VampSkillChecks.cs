namespace Ts3Fixes
{
    // Harness checks of VampSkill.cs (docs/6600). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object VampSleepySkillCheck(string what) { return VskCheck("vampsleepyskill", what, kVssWould); }
        public static object VampNightSkillCheck(string what) { return VskCheck("vampnightskill", what, kVnsWould); }
        public static object VampNightLateCheck(string what) { return VskCheck("vampnightlate", what, kVnlWould); }

        // would / fixed / errors are three slots in a row
        static object VskCheck(string sw, string what, int would)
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
            bool rows = VssOwed(true, true) == 0 && VssOwed(false, false) == 0 && VssOwed(true, false) == 1 && VssOwed(false, true) == -1;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
