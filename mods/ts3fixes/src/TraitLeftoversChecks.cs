namespace Ts3Fixes
{
    // Harness checks of TraitLeftovers.cs (docs/6802). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object TraitMoodletEndCheck(string what) { return TlvCheck("traitmoodletend", what, kTlvMood); }
        public static object SkepticSkillCheck(string what) { return TlvCheck("skepticskill", what, kTlvSkill); }

        // would / fixed / errors are three slots in a row
        static object TlvCheck(string sw, string what, int would)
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
            bool rows = TlvStep(true, true, 0f, -0.1f) == -0.1f && TlvStep(true, false, 0f, -0.1f) == 0f && TlvStep(false, true, -0.1f, -0.1f) == 0.1f && TlvStep(false, true, 0.15f, -0.1f) == 0.1f
                && TlvStep(false, true, 0f, -0.1f) == 0f && TlvStep(false, false, 0.25f, -0.1f) == 0f
                && TlvRepair(false, true, -0.1f, -0.1f) == 0.1f && TlvRepair(false, true, 0.15f, -0.1f) == 0f && TlvRepair(true, true, 0f, -0.1f) == -0.1f && TlvRepair(true, true, -0.1f, -0.1f) == 0f;
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
