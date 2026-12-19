using System;
using Ts3Fixes;

// Offline checks of LtrTraitMultCore (mods/ts3fixes/src/LtrTraitMultCore.cs, docs/2184). Shipped tuning: Office Hero 2 /
// 0.5 (loss), Nurturing 1.25, Super Nanny 1.2, Bot Fan 1.5 (code default). EA's uncorrected change as the mutant.
static class LtrTraitMultTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    static bool Near(float a, float b) { return Math.Abs(a - b) < 1e-4f; }

    // EA's product on the change (UpdateLiking's order), then the corrected one.
    static float Ea(bool gain, bool aHero, float hero, bool nur, float nm, bool nan, float sm, bool aBot, float bm)
    {
        float p = 1f;
        if (aHero) p *= hero;
        if (nur) p *= nm;
        if (nan) p *= sm;
        if (aBot) p *= bm;
        return p;
    }

    static float Net(bool gain, bool aHero, bool bHero, float hero, bool nur, float nm, bool nan, float sm, bool aBot, bool bBot, float bm)
    {
        return LtrTraitMultCore.Factor(gain, aHero, bHero, hero, nur, nm, nan, sm, aBot, bBot, bm) * Ea(gain, aHero, hero, nur, nm, nan, sm, aBot, bm);
    }

    static int Main()
    {
        // Office Hero: either side gets the bonus once
        Check(Near(Net(true, false, true, 2f, false, 1.25f, false, 1.2f, false, false, 1.5f), 2f), "Office Hero as Sim B: gain x2");
        Check(Near(Net(false, false, true, 0.5f, false, 1.25f, false, 1.2f, false, false, 1.5f), 0.5f), "Office Hero as Sim B: loss x0.5");
        Check(Near(Net(true, true, false, 2f, false, 1.25f, false, 1.2f, false, false, 1.5f), 2f), "Office Hero as Sim A: EA's x2 kept");
        Check(Near(Net(true, true, true, 2f, false, 1.25f, false, 1.2f, false, false, 1.5f), 2f), "two Office Heroes: once, as EA");
        // gain-only multipliers
        Check(Near(Net(false, false, false, 1f, true, 1.25f, false, 1.2f, false, false, 1.5f), 1f), "Nurturing: loss not scaled");
        Check(Near(Net(true, false, false, 1f, true, 1.25f, false, 1.2f, false, false, 1.5f), 1.25f), "Nurturing: gain x1.25 as EA");
        Check(Near(Net(false, false, false, 1f, false, 1.25f, true, 1.2f, false, false, 1.5f), 1f), "Super Nanny: loss not scaled");
        Check(Near(Net(true, false, false, 1f, true, 1.25f, true, 1.2f, false, false, 1.5f), 1.5f), "Nurturing + Super Nanny gain as EA");
        Check(Near(Net(false, false, false, 1f, false, 1.25f, false, 1.2f, true, false, 1.5f), 1f), "Bot Fan as A: loss not scaled");
        Check(Near(Net(true, false, false, 1f, false, 1.25f, false, 1.2f, false, true, 1.5f), 1.5f), "Bot Fan as B: gain x1.5");
        Check(Near(Net(false, false, false, 1f, false, 1.25f, false, 1.2f, false, true, 1.5f), 1f), "Bot Fan as B: loss not scaled");
        Check(Near(Net(true, false, false, 1f, false, 1.25f, false, 1.2f, true, true, 1.5f), 1.5f), "two Bot Fan Plumbots: once, as EA");
        // mixed: loss with Office Hero on B and Nurturing
        Check(Near(Net(false, false, true, 0.5f, true, 1.25f, false, 1.2f, false, false, 1.5f), 0.5f), "loss, hero B + Nurturing: x0.5");
        // odd tuning: EA's result
        Check(Near(LtrTraitMultCore.Factor(false, false, false, 1f, true, 0f, false, 1.2f, false, false, 1.5f), 1f), "Nurturing tuning 0: EA");
        Check(Near(LtrTraitMultCore.Factor(true, false, true, float.NaN, false, 1f, false, 1f, false, false, 1f), 1f), "hero NaN: EA");
        Check(Near(LtrTraitMultCore.Factor(true, false, false, 1f, false, 1f, false, 1f, false, true, float.PositiveInfinity), 1f), "bot inf: EA");
        Check(Near(LtrTraitMultCore.Factor(true, false, false, 1f, false, 1f, false, 1f, false, false, 1f), 1f), "no traits: 1");
        // Needed
        Check(!LtrTraitMultCore.Needed(true, false, false, true, true, true, false), "gain, A-side only: no correction");
        Check(LtrTraitMultCore.Needed(false, false, false, true, false, false, false), "loss with Nurturing: correction");
        Check(LtrTraitMultCore.Needed(true, false, true, false, false, false, false), "hero B: correction");
        Check(!LtrTraitMultCore.Needed(true, true, true, false, false, false, false), "heroes both sides: none");
        Check(LtrTraitMultCore.Needed(true, false, false, false, false, false, true), "bot fan B gain: correction");
        Check(!LtrTraitMultCore.Needed(false, false, false, false, false, false, true), "bot fan B loss: none");
        // scope
        Check(LtrTraitMultCore.Want(false, true, false), "NPC relationship with the base switch");
        Check(!LtrTraitMultCore.Want(true, true, false), "household relationship needs the hh switch");
        Check(LtrTraitMultCore.Want(true, false, true), "household relationship with the hh switch");
        Check(!LtrTraitMultCore.Want(false, false, true), "NPC relationship needs the base switch");
        Console.WriteLine("ltrtraitmult: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
