using System;
using Ts3Fixes;

// Offline self-check of TraitWeightsCore (docs/2092).
static class TraitWeightsTest
{
    static int sFails;
    static void Check(bool ok, string what) { if (!ok) { sFails++; if (sFails < 20) Console.WriteLine("FAIL " + what); } }

    static void Main()
    {
        // Decide(on, inSelect, foundNegAtEntry, pendingSkip, pairPositive, weightsEmpty)
        Check(TraitWeightsCore.Decide(true, true, false, false, true, true) == TraitWeightsCore.kReorder, "pair draw, on: negative weights first");
        Check(TraitWeightsCore.Decide(false, true, false, false, true, true) == TraitWeightsCore.kWould, "pair draw, off: would");
        Check(TraitWeightsCore.Decide(true, true, false, true, false, false) == TraitWeightsCore.kSkip, "pair's negative call after a reorder: skipped");
        Check(TraitWeightsCore.Decide(false, true, false, true, false, false) == TraitWeightsCore.kEa, "off: no skip");
        Check(TraitWeightsCore.Decide(true, true, true, false, true, true) == TraitWeightsCore.kEa, "positive-only branch (foundNeg at entry): EA's call");
        Check(TraitWeightsCore.Decide(true, false, false, false, true, true) == TraitWeightsCore.kEa, "outside SelectGeneticTrait: EA's call");
        Check(TraitWeightsCore.Decide(true, true, false, false, false, true) == TraitWeightsCore.kEa, "random draw (negative, remaining): EA's call");
        Check(TraitWeightsCore.Decide(true, true, false, false, true, false) == TraitWeightsCore.kEa, "list not empty: EA's call");
        // EA's read with three positive traits of weight 20 and one negative of weight 5: index 0 reads the negative trait.
        float[] pos = { 20f, 20f, 20f }, neg = { 5f };
        Check(TraitWeightsCore.WeightGiven(pos, neg, 0, false) == 20f, "EA order: the negative trait is drawn with a positive trait's weight");
        Check(TraitWeightsCore.WeightGiven(pos, neg, 0, true) == 5f, "fixed order: the negative trait keeps its own weight");
        Check(TraitWeightsCore.WeightGiven(pos, neg, 1, true) == 20f, "fixed order: a positive trait keeps its own weight");
        Console.WriteLine(sFails == 0 ? "traitweights selftest: ok" : "traitweights selftest: " + sFails + " FAIL");
        Environment.Exit(sFails == 0 ? 0 : 1);
    }
}
