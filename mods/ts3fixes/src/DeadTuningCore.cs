namespace Ts3Fixes
{
    // Game-independent rules of the dead tuning fixes (DeadTuning.cs, docs/2024). Self-check: tools/selftest/deadtuning.
    public static class DeadTuningCore
    {
        // Household rule: the base switch acts on non-household Sims only; the hh switch widens it to household, selected
        // and unknown-scope Sims. The hh switch alone does nothing.
        public static bool Applies(bool on, bool hhOn, bool player) { return on && (hhOn || !player); }

        // consignskillcurve. EA's Curve(float[], float[]) adds nothing when the lengths differ: such arrays are not used.
        public static bool CurveOk(float[] xs, float[] ys) { return xs != null && ys != null && xs.Length > 0 && xs.Length == ys.Length; }

        // EA's Curve.Fx for a curve that does not loop, xs ascending and distinct (EA sorts its points): linear between
        // two points, and linear past both ends along the first / last segment (not clamped).
        public static float Fx(float[] xs, float[] ys, float x)
        {
            if (!CurveOk(xs, ys)) return 0f;
            int n = xs.Length;
            if (n == 1) return ys[0];
            for (int i = 0; i < n - 1; i++)
            {
                if (xs[i] < x && xs[i + 1] < x) continue;
                if (xs[i] == x) return ys[i];
                if (xs[i + 1] == x) return ys[i + 1];
                return Lerp(xs[i], ys[i], xs[i + 1], ys[i + 1], x);
            }
            return Lerp(xs[n - 2], ys[n - 2], xs[n - 1], ys[n - 1], x);
        }

        static float Lerp(float ax, float ay, float bx, float by, float x) { return by - (bx - x) * ((by - ay) / (bx - ax)); }

        // studybuffbonus. One buff's bonus: the Sim has the buff, and EA's class loop does not already add a multiplier
        // for it (the buff is in AttendUniversityClassInRabbitHole.kBuffsThatModifyAcademic and this is the class).
        public static float BuffBonus(bool has, bool addedByClassList, float bonus) { return has && !addedByClassList ? bonus : 0f; }

        // EA's class loop multiplies its sum by the course load and term length entries when the index is in range
        // (courses - 1, term - 1). The bonus is added after that product, so it takes the same factors.
        public static float ClassScale(float[] load, int courses, float[] term, int termLength)
        {
            float r = 1f;
            if (load != null && courses >= 1 && courses <= load.Length) r *= load[courses - 1];
            if (term != null && termLength >= 1 && termLength <= term.Length) r *= term[termLength - 1];
            return r;
        }

        // The bonus is added to the multiplier, as the tunable's comment says. A negative bonus (Study Fatigue) never
        // turns a gain into a loss: it stops at 0. A multiplier that is already negative is left alone.
        public static float AddBonus(float multiplier, float bonus)
        {
            if (bonus == 0f || multiplier < 0f) return multiplier;
            float r = multiplier + bonus;
            return r < 0f ? 0f : r;
        }

        // geniusiqboost. The buff's multiplier scales a gain; a zero or negative multiplier, or a tuned value <= 0, is
        // left alone.
        public static float Genius(float multiplier, bool hasBuff, float k) { return hasBuff && multiplier > 0f && k > 0f ? multiplier * k : multiplier; }

        // lunacychance. EA's literal is 0.33f: a tuned value equal to it needs no own roll.
        public static bool LunacyOwnRoll(float tuned) { return tuned != 0.33f && tuned >= 0f && tuned <= 1f; }

        // While EA's AddRandomSocial runs armed, the first RandomChance01 call with EA's literal 0.33f, made on the sim
        // thread (not the autonomy worker), is EA's freak-out roll: it takes the tunable. Any other call is EA's.
        public static bool LunacyTakeRoll(bool armed, float chance, bool worker) { return armed && !worker && chance == 0.33f; }
    }
}
// mutant: ["a roll with another chance takes the tunable", "return armed && !worker && chance == 0.33f;", "return armed && !worker;"]
// mutant: ["the autonomy worker takes the tunable", "return armed && !worker && chance == 0.33f;", "return armed && chance == 0.33f;"]
// mutant: ["rolls outside AddRandomSocial take the tunable", "return armed && !worker && chance == 0.33f;", "return !worker && chance == 0.33f;"]
// mutant: ["a tuned 0.33 arms the hook", "return tuned != 0.33f && tuned >= 0f && tuned <= 1f;", "return tuned >= 0f && tuned <= 1f;"]
