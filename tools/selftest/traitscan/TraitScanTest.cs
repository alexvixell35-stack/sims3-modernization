using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of TraitScanCore (mods/ts3fixes/src/TraitScan.cs, docs/2027). The mutant rows are EA's own behaviour:
// each one must give the broken number the fix is there to change.
static class TraitScanTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Same(List<float> a, float[] b)
    {
        if (a.Count != b.Length) return false;
        for (int i = 0; i < b.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    static bool Near(float a, float b) { return a - b < 0.0001f && b - a < 0.0001f; }

    static List<float> L(params float[] w) { return new List<float>(w); }

    // EA's grandparent / parent branch around the hook: AddWeights(w, pos) then AddWeights(w, neg) on a new list, pos
    // {20, 20}, neg {1}. gp / par: which branch's lists they are (neither: lists the hook does not hold).
    static List<float> SimBranch(bool armed, bool gp, bool par)
    {
        List<float> w = new List<float>(), pos = L(20f, 20f), neg = L(1f);
        List<float> skipW = null, skipNeg = null;
        foreach (List<float> add in new List<float>[] { pos, neg })
        {
            if (armed && TraitScanCore.IwSkipNeg(w == skipW, add == skipNeg)) { skipW = null; skipNeg = null; continue; }
            int which = TraitScanCore.IwNegFirst(armed, w.Count, gp && add == pos, par && add == pos);
            if (which != 0) { w.AddRange(neg); skipW = w; skipNeg = neg; }
            w.AddRange(add);
        }
        return w;
    }

    static int Main()
    {
        // household gate
        Check(TraitScanCore.Applies(true, false, false) && TraitScanCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!TraitScanCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(TraitScanCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!TraitScanCore.Applies(false, true, true) && !TraitScanCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. traitinheritweight
        float[] pos = { 20f, 20f }, neg = { 1f };
        Check(TraitScanCore.DecodeNeg(0, 1) && !TraitScanCore.DecodeNeg(1, 1) && !TraitScanCore.DecodeNeg(0, 0), "decode: below negCount is the negative list");
        Check(Near(TraitScanCore.NegChance(pos, neg, true), 1f / 41f), "fix: Insane (1) next to two 20s is drawn 1 in 41");
        Check(Near(TraitScanCore.NegChance(pos, neg, false), 20f / 41f), "mutant (EA): Insane drawn at a positive trait's 20, 20 in 41");
        Check(Near(TraitScanCore.NegChance(new float[] { 20f }, new float[] { 5f, 1f }, true), 6f / 26f), "fix: two negatives, their own weights");
        Check(Near(TraitScanCore.NegChance(new float[] { 20f }, new float[] { 5f, 1f }, false), 25f / 26f), "mutant (EA): two negatives take the 20");
        Check(Near(TraitScanCore.NegChance(new float[] { 20f, 10f }, new float[0], false), 0f) && Near(TraitScanCore.NegChance(new float[] { 20f, 10f }, new float[0], true), 0f), "no negatives: both orders agree");
        Check(Near(TraitScanCore.NegChance(new float[] { 5f }, new float[] { 5f }, false), TraitScanCore.NegChance(new float[] { 5f }, new float[] { 5f }, true)), "equal weights: both orders agree");

        // 1. the hook on EA's AddWeights: EA's branch adds positives, then negatives, to a new list
        Check(Same(SimBranch(true, true, false), new float[] { 1f, 20f, 20f }), "fix, grandparent branch: negatives first, each weight once");
        Check(Same(SimBranch(true, false, true), new float[] { 1f, 20f, 20f }), "fix, parent branch: negatives first, each weight once");
        Check(Same(SimBranch(false, true, false), new float[] { 20f, 20f, 1f }), "off (EA): positives first");
        Check(Same(SimBranch(true, false, false), new float[] { 20f, 20f, 1f }), "other lists (the random branch): EA's order");
        Check(TraitScanCore.IwNegFirst(true, 2, true, false) == 0, "a weight list that holds weights: EA's add");
        Check(TraitScanCore.IwNegFirst(false, 0, true, true) == 0, "not armed: EA's add");
        Check(TraitScanCore.IwNegFirst(true, 0, false, true) == 2 && TraitScanCore.IwNegFirst(true, 0, true, false) == 1, "which branch's negatives");
        Check(!TraitScanCore.IwSkipNeg(true, false) && !TraitScanCore.IwSkipNeg(false, true) && TraitScanCore.IwSkipNeg(true, true), "only the add already made is skipped");

        // 2. traitrandomweight
        Check(TraitScanCore.Median(L(20f, 5f, 10f)) == 10f, "median, odd count");
        Check(TraitScanCore.Median(L(5f, 20f, 10f, 15f)) == 12.5f, "median, even count");
        Check(TraitScanCore.Median(L(0f, 0f, 5f, 5f, 5f)) == 5f, "zeros are left out");
        Check(TraitScanCore.Median(L()) == 0f && TraitScanCore.Median(L(0f)) == 0f, "no positive weight: 0");
        Check(TraitScanCore.RollWeight(true, 0f, 10f) == 10f, "listed trait at 0: the median");
        Check(TraitScanCore.RollWeight(true, 3f, 10f) == 3f, "a weight set by a tuning mod stays");
        Check(TraitScanCore.RollWeight(false, 0f, 10f) == 0f, "not listed (UntrainedHorse): EA's 0");
        Check(TraitScanCore.RollWeight(true, 0f, 0f) == 0f, "no median: EA's 0");

        // 3. lovestoswimscuba
        Check(TraitScanCore.SwimRemove(0.5f, 0.5f) && TraitScanCore.SwimRemove(1.5f, 0.5f), "the gain EA added is taken back");
        Check(!TraitScanCore.SwimRemove(0f, 0.5f) && !TraitScanCore.SwimRemove(0.2f, 0.5f), "never added (or taken already): nothing, never below 0");
        Check(!TraitScanCore.SwimRemove(1f, 0f), "multiplier 1: nothing to take back");
        Check(TraitScanCore.SwimRemove(-0.25f, -0.25f) && !TraitScanCore.SwimRemove(0f, -0.25f), "a tuned penalty is given back the same way");
        float mod = 0f;
        for (int i = 0; i < 3; i++) mod += 0.5f;  // mutant (EA): three adds, no remove
        Check(Near(mod, 1.5f), "mutant (EA): the trait re-added three times stacks to +150%");
        for (int i = 0; i < 4; i++) if (TraitScanCore.SwimRemove(mod, 0.5f)) mod -= 0.5f;
        Check(Near(mod, 0f), "fix: four removals take back the three adds and stop at 0");

        // 4. traitrollconflicts
        Check(TraitScanCore.Contradict(TraitScanCore.kGood, TraitScanCore.kMeanSpirited) && TraitScanCore.Contradict(TraitScanCore.kMeanSpirited, TraitScanCore.kGood), "Good / Mean Spirited, both orders");
        Check(TraitScanCore.Contradict(TraitScanCore.kGeniusPet, TraitScanCore.kCluelessPet) && TraitScanCore.Contradict(TraitScanCore.kLoyalPet, TraitScanCore.kIndependentPet)
            && TraitScanCore.Contradict(TraitScanCore.kShyPet, TraitScanCore.kFriendlyPet) && TraitScanCore.Contradict(TraitScanCore.kLovesTheHeat, TraitScanCore.kLovesTheCold), "the four other pairs");
        Check(!TraitScanCore.Contradict(TraitScanCore.kGood, TraitScanCore.kGood) && !TraitScanCore.Contradict(TraitScanCore.kGood, TraitScanCore.kCluelessPet)
            && !TraitScanCore.Contradict(TraitScanCore.kMeanSpirited, TraitScanCore.kGeniusPet), "no cross-pair or self conflict");
        Check(TraitScanCore.kPairs.Length == 10, "five pairs");

        // 5. couchpotatojog
        Check(TraitScanCore.CouchPotatoBlocks(true, -1f, 0f) && !TraitScanCore.CouchPotatoBlocks(true, 0f, 0f), "Couch Potato below the tunable: refused, at it: allowed (EA's < test)");
        Check(!TraitScanCore.CouchPotatoBlocks(false, -100f, 0f), "no trait: allowed");

        // 6. hydrophobicpetpuddle
        Check(TraitScanCore.PuddleBlocks(true, true), "autonomous Hydrophobic pet: refused");
        Check(!TraitScanCore.PuddleBlocks(false, true) && !TraitScanCore.PuddleBlocks(true, false), "user-directed or no trait: EA's answer");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
