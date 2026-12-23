using System;
using Ts3Fixes;

// Offline checks of DeadTuningCore (mods/ts3fixes/src/DeadTuning.cs, docs/2024): the household gate, EA's curve
// evaluation and the consignment skill term before and after the fix, the study buff bonus, the Genius IQ boost and
// the Lunacy roll rule.
static class DeadTuningTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return a - b < 0.0001f && b - a < 0.0001f; }

    static int Main()
    {
        // household gate
        Check(DeadTuningCore.Applies(true, true, true) && DeadTuningCore.Applies(true, false, false), "on: other Sims; with hh: household Sims too");
        Check(!DeadTuningCore.Applies(true, false, true), "base switch alone: never a household Sim");
        Check(!DeadTuningCore.Applies(false, true, true) && !DeadTuningCore.Applies(false, true, false), "hh alone does nothing");

        // consignment: EA's code defaults
        float[] sx = { 0f, 3f, 5f }, sy = { 0.1f, 0.5f, 0.9f };              // kSaleProbabilitySkill*
        float[] fx = { 0f, 3f, 5f, 6f }, fy = { 0.7f, 0.4f, 0.1f, 0f };      // kSaleProbabilityFrequency*
        const float w = 0.25f;                                                 // kSaleProbabilitySkillWeight
        Check(DeadTuningCore.CurveOk(sx, sy) && !DeadTuningCore.CurveOk(sx, fy) && !DeadTuningCore.CurveOk(null, sy) && !DeadTuningCore.CurveOk(new float[0], new float[0]), "arrays usable: same length, not empty");
        Check(Near(DeadTuningCore.Fx(sx, sy, 0f), 0.1f) && Near(DeadTuningCore.Fx(sx, sy, 3f), 0.5f) && Near(DeadTuningCore.Fx(sx, sy, 5f), 0.9f), "curve: the points");
        Check(Near(DeadTuningCore.Fx(sx, sy, 4f), 0.7f) && Near(DeadTuningCore.Fx(sx, sy, 1f), 0.2333333f), "curve: linear between points");
        Check(Near(DeadTuningCore.Fx(fx, fy, 7f), -0.1f) && Near(DeadTuningCore.Fx(sx, sy, 6f), 1.1f), "curve: past the last point EA extends the last segment (no clamp)");
        Check(Near(DeadTuningCore.Fx(sx, sy, -1f), -0.0333333f), "curve: before the first point EA extends the first segment");
        Check(Near(DeadTuningCore.Fx(new float[] { 2f }, new float[] { 0.4f }, 9f), 0.4f) && DeadTuningCore.Fx(sx, fy, 1f) == 0f, "curve: one point is flat, unusable arrays give 0");
        // the bug: EA's skill term falls with the skill
        Check(Near(w * DeadTuningCore.Fx(fx, fy, 0f), 0.175f) && Near(w * DeadTuningCore.Fx(fx, fy, 3f), 0.1f) && Near(w * DeadTuningCore.Fx(fx, fy, 5f), 0.025f), "EA: skill term 0.175 at level 0, 0.1 at 3, 0.025 at 5");
        // the fix: it rises
        Check(Near(w * DeadTuningCore.Fx(sx, sy, 0f), 0.025f) && Near(w * DeadTuningCore.Fx(sx, sy, 3f), 0.125f) && Near(w * DeadTuningCore.Fx(sx, sy, 5f), 0.225f), "fix: skill term 0.025 at level 0, 0.125 at 3, 0.225 at 5");
        // whole chance of an item on its first day: value 100 (0.2 * 0.3), one consign attempt (0.2 * 0.6), age 1
        // (0.2 * 0.7), Nice quality = value 0.5 (0.2 * 0.5)
        float rest = 0.2f * 0.3f + 0.2f * DeadTuningCore.Fx(fx, fy, 1f) + 0.2f * 0.7f + 0.2f * 0.5f;
        Check(Near(rest, 0.42f), "the four other terms of a 100-simoleon Nice item on its first day: 0.42");
        Check(Near(rest + w * DeadTuningCore.Fx(fx, fy, 5f), 0.445f) && Near(rest + w * DeadTuningCore.Fx(sx, sy, 5f), 0.645f), "level 5: 44.5% with EA's curve, 64.5% with the skill curve");
        Check(Near(rest + w * DeadTuningCore.Fx(fx, fy, 0f), 0.595f) && Near(rest + w * DeadTuningCore.Fx(sx, sy, 0f), 0.445f), "level 0: 59.5% with EA's curve, 44.5% with the skill curve");

        // study buffs
        Check(DeadTuningCore.BuffBonus(true, false, 0.2f) == 0.2f && DeadTuningCore.BuffBonus(false, false, 0.2f) == 0f, "a buff the Sim has adds its bonus");
        Check(DeadTuningCore.BuffBonus(true, true, 0.4f) == 0f, "a buff EA's class list already covers is not added again in class");
        Check(Near(DeadTuningCore.AddBonus(1.2f, 0.4f), 1.6f) && Near(DeadTuningCore.AddBonus(0.8f, 0.2f), 1f), "Study Holic on the hard tone 1.2 -> 1.6, Studious Studier on the light tone 0.8 -> 1.0");
        Check(Near(DeadTuningCore.AddBonus(0.8f, -0.2f), 0.6f), "Study Fatigue on the light tone 0.8 -> 0.6");
        Check(DeadTuningCore.AddBonus(0.1f, -0.2f) == 0f && DeadTuningCore.AddBonus(-0.5f, -0.2f) == -0.5f && DeadTuningCore.AddBonus(-0.5f, 0.4f) == -0.5f, "a penalty stops at 0; a negative multiplier is left alone");
        Check(DeadTuningCore.AddBonus(1f, 0f) == 1f, "no buff: unchanged");
        float[] load = { 1.25f, 1f, 0.75f, 0.5f }, term = { 1f, 0.5f };
        Check(Near(DeadTuningCore.ClassScale(load, 3, term, 1), 0.75f) && Near(DeadTuningCore.ClassScale(load, 1, term, 2), 0.625f), "class: the bonus takes EA's course load and term length factors");
        Check(DeadTuningCore.ClassScale(load, 0, term, 0) == 1f && DeadTuningCore.ClassScale(load, 5, term, 3) == 1f && DeadTuningCore.ClassScale(null, 1, null, 1) == 1f, "class: an index out of range is skipped, as EA does");

        // Genius IQ
        Check(Near(DeadTuningCore.Genius(1.2f, true, 1.15f), 1.38f) && DeadTuningCore.Genius(1.2f, false, 1.15f) == 1.2f, "Genius IQ: 1.2 -> 1.38 with the buff");
        Check(DeadTuningCore.Genius(0f, true, 1.15f) == 0f && DeadTuningCore.Genius(-1f, true, 1.15f) == -1f && DeadTuningCore.Genius(1f, true, 0f) == 1f, "Genius IQ: a loss or a bad tuned value is left alone");
        Check(Near(DeadTuningCore.Genius(DeadTuningCore.AddBonus(1.2f, 0.4f), true, 1.15f), 1.84f), "Study Holic and Genius IQ on the hard tone: (1.2 + 0.4) * 1.15");

        // Lunacy
        Check(DeadTuningCore.LunacyOwnRoll(0.5f) && !DeadTuningCore.LunacyOwnRoll(0.33f), "Lunacy: the code default 0.5 gets its own roll, a tuned 0.33 is EA's roll");
        Check(!DeadTuningCore.LunacyOwnRoll(-0.1f) && !DeadTuningCore.LunacyOwnRoll(1.5f) && DeadTuningCore.LunacyOwnRoll(0f) && DeadTuningCore.LunacyOwnRoll(1f), "Lunacy: a value outside 0-1 keeps EA's roll");
        Check(DeadTuningCore.LunacyTakeRoll(true, 0.33f, false), "Lunacy: EA's 0.33 roll inside AddRandomSocial takes the tunable");
        Check(!DeadTuningCore.LunacyTakeRoll(true, 0.5f, false) && !DeadTuningCore.LunacyTakeRoll(true, 0.25f, false), "Lunacy: a roll with another chance stays EA's");
        Check(!DeadTuningCore.LunacyTakeRoll(true, 0.33f, true), "Lunacy: a 0.33 roll on the autonomy worker stays EA's");
        Check(!DeadTuningCore.LunacyTakeRoll(false, 0.33f, false), "Lunacy: a 0.33 roll outside AddRandomSocial (not armed) stays EA's");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
