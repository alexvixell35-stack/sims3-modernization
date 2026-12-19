namespace Ts3Fixes
{
    // trapdisarmskill harness check (docs/2102). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TrapDisarmSkillCheck run: the fail chance EA rolls (input 2) against the fixed one (Handiness level) at levels 0,
        //   5 and 10 with the live tunables, plus the switch decision. off BROKEN = level 10 fails as often as level 0;
        //   on FIXED = level 10 at kChanceToFailDisarmingForHandinessLevel10.
        //   result  counters 10100-10103
        public static object TrapDisarmSkillCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "trapdisarmskill: skill rolls 10100=" + c[10100] + ", left to EA 10101=" + c[10101] + ", errors 10102=" + c[10102] + ", moved 10103=" + c[10103];
            if (what == "result") return counters;
            if (what != "run") return "trapdisarmskill <run|result>";
            string missing = TdMissing();
            if (missing.Length > 0) return "trapdisarmskill check: members missing (" + missing + "); " + counters;
            bool on = ShortcutOn("trapdisarmskill");
            float f0 = (float)sTdFail0.GetValue(null), f10 = (float)sTdFail10.GetValue(null), sm = (float)sTdSands.GetValue(null);
            int max = Sims3.Gameplay.Skills.SkillManager.GetMaximumSupportedSkillLevel(Sims3.Gameplay.Skills.SkillNames.Handiness);
            float ea = TdFailChance(f0, f10, max, 2f, false, sm);
            float l0 = TdFailChance(f0, f10, max, 0f, false, sm), l10 = TdFailChance(f0, f10, max, max, false, sm);
            bool used = TdDecide(on, true);
            bool control = TdDecide(false, true) || TdDecide(on, false);
            string verdict = control ? "UNEXPECTED" : (used ? "FIXED" : "BROKEN");
            return "trapdisarmskill check (switch " + (on ? "on" : "off") + "): fail chance EA=" + ea.ToString("0.000") + " at every level; fixed level0="
                + l0.ToString("0.000") + " level" + max + "=" + l10.ToString("0.000") + "; copy used=" + used + "; live: " + EpLive(typeof(TdsHook), 1)
                + "; verdict: " + verdict + "; " + counters;
        }
    }
}
