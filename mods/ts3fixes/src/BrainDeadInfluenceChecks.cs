namespace Ts3Fixes
{
    // braindeadinfluence harness check (docs/2950 section 7). Read-only.
    public static partial class Fixes
    {
        // BrainDeadInfluenceCheck run: the pure rules. result: one line "braindeadinfluence result (switch on|off): would 45422=,
        //   gains 45420=, callbacks 45421=, guard 45424=, errors 45423=" (also to ts3native.log)
        public static object BrainDeadInfluenceCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("braindeadinfluence");
            if (what == "result")
            {
                string line = "braindeadinfluence result (switch " + (on ? "on" : "off") + "): would 45422=" + c[kBdiWould] + ", gains 45420=" + c[kBdiGain]
                    + ", callbacks 45421=" + c[kBdiCallback] + ", guard 45424=" + c[kBdiGuard] + ", errors 45423=" + c[kBdiErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "braindeadinfluence <run|result>";
            bool rows = System.Math.Abs(BdiGain(2.15f, 1.15f) - 1f / 1.15f) < 0.001f && BdiGain(0f, 1.15f) == 0f && BdiGain(2.15f, 1f) == 2.15f
                && System.Math.Abs(BdiGain(2.5f, 1.15f) - (0.35f + 1f / 1.15f)) < 0.001f && BdiGain(0.5f, 1.15f) == 0f
                && System.Math.Abs(BdiFactor(1.15f, 1.15f) - 1f / 1.15f) < 0.001f && System.Math.Abs(BdiFactor(2.5f, 1.15f) - 1.35f / 2.5f) < 0.001f
                && BdiFactor(0.5f, 1.15f) == 1f
                && BdiInfluence(Sims3.Gameplay.Skills.SkillNames.InfluenceNerd) && !BdiInfluence(Sims3.Gameplay.Skills.SkillNames.Logic);
            return "braindeadinfluence check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED")
                + "; would 45422=" + c[kBdiWould] + ", gains 45420=" + c[kBdiGain] + ", callbacks 45421=" + c[kBdiCallback] + ", errors 45423=" + c[kBdiErrors];
        }
    }
}
