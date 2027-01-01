using System;
using Ts3Fixes;

// Offline checks of LtrTraitMultCore (mods/ts3fixes/src/LtrTraitMultCore.cs, docs/2184). Shipped tuning: Office Hero 2 /
// 0.5 (loss), Bot Fan 1.5 (code default). Nurturing and Super Nanny are ltrgainloss's (docs/2026). EA's uncorrected change as the mutant.
static class LtrTraitMultTest
{
    static int sFail, sRun;
    static void Check(bool ok, string what) { sRun++; if (!ok) { sFail++; Console.WriteLine("FAIL " + what); } }
    static bool Near(float a, float b) { return Math.Abs(a - b) < 1e-4f; }

    // EA's product on the change (UpdateLiking's order), then the corrected one.
    static float Ea(bool gain, bool aHero, float hero, bool aBot, float bm)
    {
        float p = 1f;
        if (aHero) p *= hero;
        if (aBot) p *= bm;
        return p;
    }

    static float Net(bool gain, bool aHero, bool bHero, float hero, bool aBot, bool bBot, float bm)
    {
        return LtrTraitMultCore.Factor(gain, aHero, bHero, hero, aBot, bBot, bm) * Ea(gain, aHero, hero, aBot, bm);
    }

    static int Main()
    {
        // Office Hero: either side gets the bonus once
        Check(Near(Net(true, false, true, 2f, false, false, 1.5f), 2f), "Office Hero as Sim B: gain x2");
        Check(Near(Net(false, false, true, 0.5f, false, false, 1.5f), 0.5f), "Office Hero as Sim B: loss x0.5");
        Check(Near(Net(true, true, false, 2f, false, false, 1.5f), 2f), "Office Hero as Sim A: EA's x2 kept");
        Check(Near(Net(true, true, true, 2f, false, false, 1.5f), 2f), "two Office Heroes: once, as EA");
        // gain-only multipliers
        Check(Near(Net(false, false, false, 1f, true, false, 1.5f), 1f), "Bot Fan as A: loss not scaled");
        Check(Near(Net(true, false, false, 1f, false, true, 1.5f), 1.5f), "Bot Fan as B: gain x1.5");
        Check(Near(Net(false, false, false, 1f, false, true, 1.5f), 1f), "Bot Fan as B: loss not scaled");
        Check(Near(Net(true, false, false, 1f, true, true, 1.5f), 1.5f), "two Bot Fan Plumbots: once, as EA");
        // odd tuning: EA's result
        Check(Near(LtrTraitMultCore.Factor(true, false, true, float.NaN, false, false, 1f), 1f), "hero NaN: EA");
        Check(Near(LtrTraitMultCore.Factor(true, false, false, 1f, false, true, float.PositiveInfinity), 1f), "bot inf: EA");
        Check(Near(LtrTraitMultCore.Factor(true, false, false, 1f, false, false, 1f), 1f), "no traits: 1");
        // Needed
        Check(!LtrTraitMultCore.Needed(true, false, false, true, false), "gain, A-side only: no correction");
        Check(LtrTraitMultCore.Needed(true, false, true, false, false), "hero B: correction");
        Check(!LtrTraitMultCore.Needed(true, true, true, false, false), "heroes both sides: none");
        Check(LtrTraitMultCore.Needed(true, false, false, false, true), "bot fan B gain: correction");
        Check(!LtrTraitMultCore.Needed(false, false, false, false, true), "bot fan B loss: none");
        // scope
        Check(LtrTraitMultCore.Want(false, true, false), "NPC relationship with the base switch");
        Check(!LtrTraitMultCore.Want(true, true, false), "household relationship needs the hh switch");
        Check(LtrTraitMultCore.Want(true, false, true), "household relationship with the hh switch");
        Check(!LtrTraitMultCore.Want(false, false, true), "NPC relationship needs the base switch");
        // officeheroboth on the same method: for every switch setting the two together give the bonus once
        for (int i = 0; i < 64; i++)
        {
            bool hookIn = (i & 1) != 0, on = (i & 2) != 0, hh = (i & 4) != 0, player = (i & 8) != 0, gain = (i & 16) != 0, mine = (i & 32) != 0;
            float m = gain ? 2f : 0.5f;
            bool done = LtrTraitMultCore.HeroDone(hookIn, on, hh, player), other = hookIn && on && (!player || hh);
            float net = (other ? m : 1f) * (mine ? LtrTraitMultCore.Factor(gain, false, !done, m, false, false, 1.5f) : 1f);
            Check(Near(net, mine || other ? m : 1f), "Office Hero as Sim B with the other fix, setting " + i);
        }
        Check(Near(LtrTraitMultCore.Factor(true, false, false, 2f, false, true, 1.5f), 1.5f), "the Bot Fan part stays when the other fix does the Office Hero");
        Console.WriteLine("ltrtraitmult: " + (sRun - sFail) + "/" + sRun + " pass");
        return sFail == 0 ? 0 : 1;
    }
}
