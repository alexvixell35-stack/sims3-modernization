namespace Ts3Fixes
{
    // Game-independent rule of takeariskscale (TakeARiskGuard.cs, docs/2220). Self-check: tools/selftest/takeariskscale.
    public static class TakeARiskScaleCore
    {
        // Who gets the fix: a career owned by a Sim of the active household under the hh switch, all others under the base switch.
        public static bool Want(bool player, bool on, bool hhOn)
        {
            return player ? hhOn : on;
        }

        // Political.PoliticalTakeARisk draws RandomUtil.GetFloat(1, 100) and compares it with kChanceRiskOutcome1..3, which
        // EA ships on a 0-1 scale ("Range:0-1f"; 0.1 / 0.3 / 0.4, outcome 4 = 0.2 is the remainder). The draw never falls
        // under them, so only the last outcome runs. The factor that puts the chances on the draw's scale: 100 when every
        // chance is within 0-1 and they sum to at most 1 (EA's shipped scale); 1 (EA's comparison unchanged) for any other
        // tuning, such as a mod that already retuned them to percents.
        public static float Scale(float o1, float o2, float o3, float o4)
        {
            if (!(o1 >= 0f && o2 >= 0f && o3 >= 0f && o4 >= 0f)) return 1f;  // NaN or a negative chance: leave EA's comparison
            float sum = o1 + o2 + o3 + o4;
            if (sum <= 0f || sum > 1.001f) return 1f;  // percents (a retuned mod) or chances over 1 in total
            return 100f;
        }

        // EA's outcome for a draw n against chances already multiplied by the scale: 1 Research (promotion flag),
        // 2 Proposal (the boss likes the Sim more), 3 Brown-nose, 4 Proposal fail (boss and co-workers like the Sim less).
        public static int Outcome(float n, float o1, float o2, float o3)
        {
            if (n < o1) return 1;
            if (n < o1 + o2) return 2;
            if (n < o1 + o2 + o3) return 3;
            return 4;
        }
    }
}
