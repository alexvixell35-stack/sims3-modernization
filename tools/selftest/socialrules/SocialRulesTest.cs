using System;
using Ts3Fixes;

// Offline checks of SocialRulesCore (mods/ts3fixes/src/SocialRules.cs, docs/2023).
static class SocialRulesTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return a - b < 0.0001f && b - a < 0.0001f; }

    // a rule with no condition but the named ones
    static float W(bool general = false, bool speechAct = false, bool stcSign = false, bool stCom = false, bool stCtx = false, bool mood = false,
        bool ltr = false, int min = -100, int max = 100, int actorTraits = 0, int targetTraits = 0, bool skill = false, int skillLevel = -1,
        bool proc = false, bool partner = false, bool rep = false, bool betrayed = false, bool wrongGender = false, int thirdParty = 0)
    {
        return SocialRulesCore.Weight(general, speechAct, stcSign, stCom, stCtx, mood, ltr, min, max, actorTraits, targetTraits, skill, skillLevel,
            false, false, false, false, proc, partner, rep, false, false, betrayed, wrongGender, thirdParty);
    }

    static string S(int[] p)
    {
        if (p == null) return "same";
        string s = "";
        foreach (int i in p) s += i;
        return s;
    }

    static int Main()
    {
        // household gate
        Check(SocialRulesCore.Applies(true, false, false) && SocialRulesCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!SocialRulesCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(SocialRulesCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!SocialRulesCore.Applies(false, true, true) && !SocialRulesCore.Applies(false, true, false), "hh switch alone does nothing");

        // tie weight = EA's Specificity() without the override
        Check(Near(W(), 1f) && Near(W(general: true), 0.9f), "no condition: 1, general rule 0.9");
        Check(Near(W(min: 60, proc: true), 29.8f), "Ask for a Raise rule 19 (liking >= 60, proc test): 1 + 3 + 0.8 + 25");
        Check(Near(W(max: 40), 4.3f), "Ask for a Raise rule 18 (liking <= 40): 1 + 3 + 0.3");
        Check(Near(W(targetTraits: 2), 17f) && Near(W(actorTraits: 1), 5f), "traits: 8 per target trait, 4 per actor trait");
        Check(Near(W(general: true, ltr: true), 3.9f) && Near(W(general: true, proc: true), 25.9f), "general Friendly tie at 30.9: the proc rule outweighs the Enemy rule");
        Check(Near(W(skill: true, skillLevel: 3), 5.8f) && Near(W(stCom: true), 2f) && Near(W(stCtx: true), 3f) && Near(W(mood: true), 11f), "skill, context, mood");
        Check(Near(W(speechAct: true, stcSign: true), 2f) && Near(W(partner: true), 9f) && Near(W(rep: true), 11f), "speech act, context sign, partner, repetition");
        Check(Near(W(betrayed: true), 21f) && Near(W(wrongGender: true), 31f) && Near(W(thirdParty: 1), 51f) && Near(W(thirdParty: 2), 1f), "betrayed, wrong gender, third party 1 only");
        Check(Near(SocialRulesCore.Weight(false, false, false, false, false, false, false, -100, 100, 0, 0, false, -1, true, true, true, true, false, false, false, true, true, false, false, 0), 59f), "effectiveness 5 + 5 + 4 + 4, ages 20 + 20");

        // order: EA's qsort leaves a tied pair reversed; the defined order is by weight, then data index
        // Hunt Collectable: two rules with no condition, Friendly (index 0) and Boring (index 1); EA's list is [1, 0]
        Check(S(SocialRulesCore.Order(new float[] { 1f, 1f }, new float[] { 1f, 1f }, new int[] { 1, 0 })) == "10", "equal priority and weight: data index, the first reply of the data wins");
        Check(S(SocialRulesCore.Order(new float[] { 1f, 1f }, new float[] { 1f, 1f }, new int[] { 0, 1 })) == "same", "already in data order: nothing to do");
        // Ask for a Raise at 52: EA's list is [19, 18, 17]; 17 has no condition. Data index alone would put 17 first.
        Check(S(SocialRulesCore.Order(new float[] { 52f, 52f, 52f }, new float[] { 29.8f, 4.3f, 1f }, new int[] { 19, 18, 17 })) == "same", "the rule with more conditions stays before the catch-all of the same priority");
        Check(S(SocialRulesCore.Order(new float[] { 52f, 52f, 52f }, new float[] { 1f, 4.3f, 29.8f }, new int[] { 17, 18, 19 })) == "210", "catch-all first: moved behind the rules with conditions");
        // Ask About Partner at 47: EA's list is [4 (no condition), 3 (context Amorous)]
        Check(S(SocialRulesCore.Order(new float[] { 47f, 47f }, new float[] { 1f, 2f }, new int[] { 4, 3 })) == "10", "a rule hidden behind a catch-all of the same priority comes first");
        // priority is never crossed: an XML override stays the first key
        Check(S(SocialRulesCore.Order(new float[] { 80f, 50f, 50f, 9f }, new float[] { 1f, 1f, 30f, 99f }, new int[] { 3, 2, 1, 0 })) == "0213", "weight and index only order rules of equal priority");
        Check(S(SocialRulesCore.Order(new float[] { 9f, 80f }, new float[] { 1f, 1f }, new int[] { 0, 1 })) == "10", "an unsorted list is sorted by priority");
        Check(S(SocialRulesCore.Order(new float[] { 5f, 5f, 5f }, new float[] { 2f, 2f, 2f }, new int[] { 7, 7, 7 })) == "same", "equal on every key: the list's own order stays");
        Check(S(SocialRulesCore.Order(new float[] { 5f }, new float[] { 2f }, new int[] { 0 })) == "same" && SocialRulesCore.Order(null, null, null) == null, "one rule, no list");
        Check(SocialRulesCore.Order(new float[] { 5f, 5f }, new float[] { 2f }, new int[] { 1, 0 }) == null, "arrays of different length: left alone");
        Check(S(SocialRulesCore.Order(new float[] { float.NaN, 5f, 5f }, new float[] { 1f, 1f, 1f }, new int[] { 0, 2, 1 })) == "021", "a NaN priority keeps its place");
        // the result is a permutation and applying it twice changes nothing
        float[] pr = { 3f, 7f, 7f, 3f, 7f, 1f }, we = { 1f, 2f, 9f, 5f, 2f, 1f };
        int[] ix = { 5, 4, 3, 2, 1, 0 };
        int[] p = SocialRulesCore.Order(pr, we, ix);
        Check(S(p) == "241305", "mixed list: 7s by weight then index, then the 3s, then the 1");
        float[] pr2 = new float[6], we2 = new float[6];
        int[] ix2 = new int[6];
        for (int i = 0; i < 6; i++) { pr2[i] = pr[p[i]]; we2[i] = we[p[i]]; ix2[i] = ix[p[i]]; }
        Check(SocialRulesCore.Order(pr2, we2, ix2) == null, "the defined order is stable under a second pass");

        // desired commodity
        Check(SocialRulesCore.DesireStale(false, 0, 5), "first Get of the session: computed for this target");
        Check(SocialRulesCore.DesireStale(true, 4, 5), "computed for another Sim: computed again");
        Check(!SocialRulesCore.DesireStale(true, 5, 5), "computed for this Sim: EA's stored value");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
