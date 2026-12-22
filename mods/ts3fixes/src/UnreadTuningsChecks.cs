namespace Ts3Fixes
{
    // Harness checks of UnreadTunings.cs (docs/7600). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object MartialFightSkillCheck(string what) { return WutCheck("martialfightskill", what, kWutFight); }
        public static object FireGasLeakCheck(string what) { return WutCheck("firegasleak", what, kWutFire); }
        public static object ChildToyScoreCheck(string what) { return WutCheck("childtoyscore", what, kWutToy); }

        // would / fixed / errors are three slots in a row
        static object WutCheck(string sw, string what, int would)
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
            bool rows = WutSkillTerm(10, 2, 0.125f) == 1f && WutSkillTerm(1, 9, 0.125f) == -1f && WutSkillTerm(5, 5, 0.125f) == 0f && System.Math.Abs(WutNoLeak(84f, 1.2f) - 70f) < 0.01f && WutNoLeak(5f, 0f) == 5f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
