using System;
using Ts3Fixes;

// Offline checks of SocialRelCore (mods/ts3fixes/src/SocialRel.cs, docs/2026). The mutant rows are EA's own formulas:
// each one must give the broken number the fix is there to change.
static class SocialRelTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return a - b < 0.0001f && b - a < 0.0001f; }

    // EA's UpdateLiking tail for the three factors: every change is multiplied
    static float EaLiking(float change, float factor) { return change * factor; }

    // EA's context-switch tests: the values before the social on both sides
    static int EaFun(bool intPos, bool unintNeg, bool intNeg, bool oldPositive, float oldValue)
    {
        return SocialRelCore.FunFlags(intPos, unintNeg, intNeg, oldPositive, oldPositive, true, oldValue, oldValue, false);
    }

    static int Main()
    {
        // household gate
        Check(SocialRelCore.Applies(true, false, false) && SocialRelCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!SocialRelCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(SocialRelCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!SocialRelCore.Applies(false, true, true) && !SocialRelCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. ltrgainloss
        float nurt = SocialRelCore.GainFactor(true, 1.5f, false, 1.1f, false, 1f);
        Check(Near(nurt, 1.5f), "Nurturing alone: 1.5");
        Check(Near(SocialRelCore.GainFactor(true, 1.5f, true, 1.1f, true, 1.2f), 1.98f), "all three: the product");
        Check(Near(SocialRelCore.GainFactor(false, 1.5f, false, 1.1f, false, 1.2f), 1f), "none: 1");
        Check(Near(EaLiking(-10f, nurt), -15f), "mutant (EA): a Nurturing Sim's loss of 10 with a child is 15");
        Check(Near(EaLiking(SocialRelCore.LossInput(-10f, nurt), nurt), -10f), "fix: the loss stays 10");
        Check(SocialRelCore.LossInput(10f, nurt) == 10f && Near(EaLiking(SocialRelCore.LossInput(10f, nurt), nurt), 15f), "a gain keeps the multiplier");
        Check(SocialRelCore.LossInput(0f, nurt) == 0f && SocialRelCore.LossInput(-10f, 1f) == -10f, "zero change, factor 1: untouched");
        Check(SocialRelCore.LossInput(-10f, 0f) == -10f && SocialRelCore.LossInput(-10f, -2f) == -10f, "factor 0 or negative: left to EA");
        Check(SocialRelCore.LossInput(-10f, float.NaN) == -10f && SocialRelCore.LossInput(-10f, float.PositiveInfinity) == -10f, "factor NaN or infinite: left to EA");
        float nan = SocialRelCore.LossInput(float.NaN, nurt);
        Check(float.IsNaN(nan), "NaN change: handed on as it is");
        Check(Near(EaLiking(SocialRelCore.LossInput(-2.5f, 1.98f), 1.98f), -2.5f), "midnight decay with all three factors: unscaled");
        Check(SocialRelCore.LossInput(-10f, 0.5f) == -20f, "a factor under 1 is undone as well (EA would halve the loss)");

        // 2. kissmakeupliking (Romantic Interest row: 30 to 100)
        Check(SocialRelCore.KissLiking(95f, 31f, 30f, 100f) == 95f, "a pair at 95 that EA rolled to 31 stays at 95");
        Check(SocialRelCore.KissLiking(50f, 100f, 30f, 100f) == 50f, "a pair at 50 that EA rolled to 100 stays at 50");
        Check(SocialRelCore.KissLiking(10f, 77f, 30f, 100f) == 30f && SocialRelCore.KissLiking(-40f, 77f, 30f, 100f) == 30f, "below the state's range: its minimum");
        Check(SocialRelCore.KissLiking(100f, 40f, 30f, 90f) == 90f, "above the state's range: its maximum");
        Check(SocialRelCore.KissLiking(60f, 60f, 30f, 100f) == 60f && SocialRelCore.KissLiking(10f, 10f, 30f, 100f) == 10f, "nothing rolled (EA skipped the change): untouched");
        Check(SocialRelCore.KissLiking(60f, 45f, 100f, 30f) == 45f && SocialRelCore.KissLiking(60f, 45f, float.NaN, 100f) == 45f, "no range: EA's roll");
        Check(SocialRelCore.KissLiking(float.NaN, 45f, 30f, 100f) == 45f, "NaN before: EA's roll");
        Check(SocialRelCore.KissLiking(30f, 99f, 30f, 100f) == 30f && SocialRelCore.KissLiking(100f, 31f, 30f, 100f) == 100f, "range ends are inside");

        // 2b. kissmakeupkeep
        Check(SocialRelCore.KissKeep(true, true, true) == 1 && SocialRelCore.KissKeep(true, true, false) == 2, "partners on EA's body: kept, or counted with the switch off");
        Check(SocialRelCore.KissKeep(true, false, true) == 0 && SocialRelCore.KissKeep(false, true, true) == 0 && SocialRelCore.KissKeep(false, true, false) == 0, "no partners, or another body: the installed callback");

        // 3. petbffactor
        Check(SocialRelCore.BffSwap(true, false, true), "pet BFF, the human first: swapped");
        Check(!SocialRelCore.BffSwap(true, true, false), "pet BFF, the pet first (the player's BFF interaction): as EA");
        Check(!SocialRelCore.BffSwap(false, false, true) && !SocialRelCore.BffSwap(false, false, false), "human BFF: never swapped");
        Check(!SocialRelCore.BffSwap(true, true, true) && !SocialRelCore.BffSwap(true, false, false), "two pets or two humans: as EA");

        // 4. stcdecayoffender
        Check(Near(SocialRelCore.Decayed(400f, 0.5f), 200f), "400 at 0.5: 200");
        Check(Near(SocialRelCore.Decayed(2f, 0.5f), 2f) && Near(SocialRelCore.Decayed(1.5f, 0.5f), 1.5f), "not above 1 / rate: EA leaves the value");
        Check(SocialRelCore.KeepOffender(true, true, true, 200f) && SocialRelCore.KeepOffender(true, true, true, 100f), "asymmetric, 100 or more left: the offender is kept");
        Check(!SocialRelCore.KeepOffender(true, true, true, 99.9f), "below 100: EA's reset to Friendly");
        Check(!SocialRelCore.KeepOffender(false, true, true, 200f), "symmetric commodity: EA's method");
        Check(!SocialRelCore.KeepOffender(true, false, true, 200f) && !SocialRelCore.KeepOffender(true, true, false, 200f), "no perceived Sim or no other Sim: EA's method");
        Check(SocialRelCore.KeepOffender(true, true, true, float.NaN), "NaN is not below 100: EA's else branch too");
        Check(!SocialRelCore.KeepOffender(true, true, true, SocialRelCore.Decayed(150f, 0.5f)), "150 halves to 75: reset");

        // 5. contextswitchfun
        const int both = SocialRelCore.kActorGain | SocialRelCore.kTargetGain;
        Check(EaFun(true, false, false, false, 50f) == 0 && EaFun(false, true, false, true, 50f) == 0 && EaFun(false, false, true, true, 50f) == 0, "mutant (EA): before against before never fires");
        Check(SocialRelCore.FunFlags(true, false, false, false, true, false, 150f, 20f, true) == both, "positive social, context turns positive: Fun for both");
        Check(SocialRelCore.FunFlags(true, false, false, true, true, true, 90f, 120f, true) == both, "positive social, same commodity one level up: Fun for both");
        Check(SocialRelCore.FunFlags(true, false, false, true, true, true, 90f, 99f, false) == 0, "grew inside the same level: nothing");
        Check(SocialRelCore.FunFlags(true, false, false, true, true, false, 90f, 120f, true) == 0, "another positive commodity, old one not Neutral: nothing");
        Check(SocialRelCore.FunFlags(true, false, false, true, true, true, 120f, 90f, true) == 0, "value fell: nothing");
        Check(SocialRelCore.FunFlags(false, true, false, true, false, false, 90f, 30f, true) == SocialRelCore.kActorLoss, "social that went wrong, context turns negative: the actor loses Fun");
        Check(SocialRelCore.FunFlags(false, false, true, true, false, false, 90f, 30f, true) == SocialRelCore.kTargetLoss, "insult, context turns negative: the target loses Fun");
        Check(SocialRelCore.FunFlags(false, false, true, false, false, true, 110f, 210f, true) == SocialRelCore.kTargetLoss, "insult, negative context one level deeper: the target loses Fun");
        Check(SocialRelCore.FunFlags(false, true, false, false, false, true, 110f, 150f, false) == 0, "negative context, same level: nothing");
        Check(SocialRelCore.FunFlags(false, false, false, false, true, true, 0f, 500f, true) == 0, "no intent class: nothing");
        Check(SocialRelCore.FunFlags(true, false, false, false, false, false, 0f, 0f, false) == 0, "pair with a pet (the context never moves): nothing");
        Check(SocialRelCore.SnapFresh(100, 100, 50) && SocialRelCore.SnapFresh(100, 150, 50), "snapshot inside its age: used");
        Check(!SocialRelCore.SnapFresh(100, 151, 50) && !SocialRelCore.SnapFresh(100, 99, 50), "too old or from a later clock: dropped");

        // 6. petbonushuman
        Check(SocialRelCore.StripPetBonus(true, true, false) && SocialRelCore.StripPetBonus(true, false, true) && SocialRelCore.StripPetBonus(true, true, true), "human target, Animal Lover or Raised By Wolves: no pet bonus");
        Check(!SocialRelCore.StripPetBonus(false, true, true), "pet target: EA's bonus");
        Check(!SocialRelCore.StripPetBonus(true, false, false), "no such trait: EA's method untouched");

        // 7. dislikeschildrenvisit
        Check(SocialRelCore.DislikesHolds(true, true, true, false, 0f, false) && SocialRelCore.DislikesHolds(true, true, true, true, 19.9f, false), "child of another home, no relationship or liking under 20");
        Check(!SocialRelCore.DislikesHolds(true, true, true, true, 20f, false), "liking 20: EA lets them talk");
        Check(!SocialRelCore.DislikesHolds(true, true, true, false, 0f, true), "own household: never");
        Check(!SocialRelCore.DislikesHolds(false, true, true, false, 0f, false) && !SocialRelCore.DislikesHolds(true, false, true, false, 0f, false) && !SocialRelCore.DislikesHolds(true, true, false, false, 0f, false), "pet, teen or older, no trait: never");
        Check(SocialRelCore.DislikesResult(false, false, 2f, 1.5f) == 0f && SocialRelCore.DislikesResult(false, false, 2f, 2.2f) == 0f, "visit (1.5) or party (2.2): 0");
        Check(SocialRelCore.DislikesResult(false, false, 2f, 0f) == 0f, "community lot: EA's 0 stays");
        Check(SocialRelCore.DislikesResult(false, true, 2f, 1.5f) == 2f, "Social Butterfly lifts the 0, as EA's tail does");
        Check(SocialRelCore.DislikesResult(true, false, 2f, 0.5f) == 0.5f && SocialRelCore.DislikesResult(true, true, 2f, 0.5f) == 0.5f, "Inner Beauty: EA's value");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
