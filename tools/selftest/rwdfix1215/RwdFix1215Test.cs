using System;
using Ts3Fixes;

// Offline checks of RewardFix1215Core (mods/ts3fixes/src/RewardFix1215Core.cs, docs/2056). EA's own formulas as mutants.
static class RwdFix1215Test
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }

    // EA's A-side rule: the multiplier only when A is the hero with B as coworker
    static float EaHero(float change, bool aHeroWithB, float g, float l) { return aHeroWithB ? (change > 0f ? change * g : change * l) : change; }

    static int Main()
    {
        float g = 1.5f, l = 0.5f;
        // mutant (EA): hero is B, so no bonus at all
        Check(EaHero(10f, false, g, l) == 10f, "mutant (EA): hero on side B gets no bonus");
        // fix: B-side factor, same sign rule
        Check(RewardFix1215Core.HeroFactor(10f, false, true, g, l) == 1.5f, "fix: gain on side B x1.5");
        Check(RewardFix1215Core.HeroFactor(-10f, false, true, g, l) == 0.5f, "fix: loss on side B x0.5");
        Check(RewardFix1215Core.HeroFactor(10f, true, true, g, l) == 1f, "fix: both heroes, EA's A rule fired, no second multiplier");
        Check(RewardFix1215Core.HeroFactor(10f, false, false, g, l) == 1f, "fix: B not hero with A: nothing");
        Check(RewardFix1215Core.HeroFactor(0f, false, true, g, l) == 1f && RewardFix1215Core.HeroFactor(float.NaN, false, true, g, l) == 1f, "fix: zero / NaN change left alone");
        // commutes with ltrgainloss (divide a loss by the gain factor first, EA multiplies it back)
        float gainFactor = 1.25f, loss = -8f;
        float order1 = (loss / gainFactor) * RewardFix1215Core.HeroFactor(loss, false, true, g, l) * gainFactor;
        float order2 = (loss * RewardFix1215Core.HeroFactor(loss, false, true, g, l)) / gainFactor * gainFactor;
        Check(Math.Abs(order1 - order2) < 1e-4f && Math.Abs(order1 - loss * l) < 1e-4f, "fix: the hero factor commutes with the loss divide");

        // EA refund under Happily Ever After: lifetime and spendable both +2*score
        float life = 100f, spend = 30f; int score = 50;
        float life2 = life + 2 * score, spend2 = spend + 2 * score;
        Check(life2 == 200f && spend2 == 130f && RewardFix1215Core.Refunded(life, life2, spend, spend2), "mutant (EA): refund doubled and added to lifetime");
        Check(RewardFix1215Core.Spendable(spend, score) == 80f, "fix: spendable = before + score");
        Check(!RewardFix1215Core.Refunded(life, life, spend, spend), "no refund (not selectable): nothing to put right");

        Check(RewardFix1215Core.OwnsPair(3, 7) && !RewardFix1215Core.OwnsPair(7, 3) && !RewardFix1215Core.OwnsPair(5, 5), "pair owned by the lower id only");
        Check(RewardFix1215Core.LearnPair(true, false) && RewardFix1215Core.LearnPair(false, true) && !RewardFix1215Core.LearnPair(false, false), "learn: same household or blood related");
        Console.WriteLine("rwdfix1215: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
