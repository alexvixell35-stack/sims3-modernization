using System;
using Ts3Fixes;

// Offline checks of WishEngineCore (wish engine fixes, docs/924): what each switch changes against EA's answer.
static class WishEngineTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // wishweightscalehh: EA's CalculateWeight answers 1 (no weights, no gate), 0.01 (no weights, gate passed),
        // -1 (excluded by a gate), or sum(weight x score) / 100 (any weight)
        Check(WishEngineCore.Weight(true, 0f, 0.01f) == 1f, "on, no weights, gate passed: 1 as the plain path");
        Check(WishEngineCore.Weight(false, 0f, 0.01f) == 0.01f, "off: EA's 0.01");
        Check(WishEngineCore.Weight(true, 0f, 1f) == 1f, "on, no weights, no gate: EA's 1 stays");
        Check(WishEngineCore.Weight(true, 0f, -1f) == -1f, "on, excluded by a gate: stays excluded");
        Check(WishEngineCore.Weight(true, 50f, 0.3f) == 0.3f, "on, a node with weights: EA's weight");
        Check(WishEngineCore.Weight(true, 50f, 0.01f) == 0.01f, "on, weights with a low score: EA's weight");
        Check(WishEngineCore.GatedZeroWeight(0f, 0.01f), "the gated case is the one changed");
        Check(!WishEngineCore.GatedZeroWeight(0f, 1f), "the plain path is not counted");
        Check(!WishEngineCore.GatedZeroWeight(0f, -1f), "an exclusion is not counted");
        Check(!WishEngineCore.GatedZeroWeight(20f, 0.01f), "a node with weights is not counted");

        // wishretirehh: LeftPanel(visible, stillOffered, stillActive, complete, promised, nonPromiseChildren, repeatable)
        Check(WishEngineCore.LeftPanel(true, false, true, false, false, 0, false) == WishEngineCore.Retire, "left unpromised, childless, not repeatable: retire");
        Check(WishEngineCore.LeftPanel(true, false, true, false, false, 2, false) == WishEngineCore.KeepChain, "children an unseen completion would roll: kept");
        Check(WishEngineCore.LeftPanel(true, false, true, false, false, 0, true) == WishEngineCore.KeepRepeat, "repeatable: kept for EA's return");
        Check(WishEngineCore.LeftPanel(true, false, true, false, true, 0, false) == WishEngineCore.NotLeft, "promised: not touched");
        Check(WishEngineCore.LeftPanel(true, false, true, true, false, 0, false) == WishEngineCore.NotLeft, "completed: EA removes it");
        Check(WishEngineCore.LeftPanel(true, false, false, false, false, 0, false) == WishEngineCore.NotLeft, "no longer active: nothing to do");
        Check(WishEngineCore.LeftPanel(true, true, true, false, false, 0, false) == WishEngineCore.NotLeft, "still offered: not touched");
        Check(WishEngineCore.LeftPanel(false, false, true, false, false, 0, false) == WishEngineCore.NotLeft, "hidden node: not a wish");
        Check(WishEngineCore.DroppedPick(false, false, false, 0), "dropped pick, no children: retire");
        Check(!WishEngineCore.DroppedPick(true, false, false, 0), "the selected wish: keep");
        Check(!WishEngineCore.DroppedPick(false, true, false, 0), "still scored: EA's own cleanup handles it");
        Check(!WishEngineCore.DroppedPick(false, false, true, 0), "null_dream: never active");
        Check(!WishEngineCore.DroppedPick(false, false, false, 2), "has children: a chain, keep");

        Console.WriteLine("wishengine selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
