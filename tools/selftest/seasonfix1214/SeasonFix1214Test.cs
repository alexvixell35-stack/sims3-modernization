using System;
using Ts3Fixes;

// Offline checks of SeasonFix1214Core (mods/ts3fixes/src/SeasonFix1214.cs, docs/2045). The mutant rows are EA's own code:
// each one must give the broken result the fix is there to change.
static class SeasonFix1214Test
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b, float eps) { return a - b < eps && b - a < eps; }

    // Shares of the four gift tiers over the roll RandomUtil.GetFloat(1f) + delta, swept in 200000 equal steps.
    static float[] Shares(float bad, float age, float trait, float delta, bool hasAge, bool hasTrait)
    {
        const int n = 200000;
        int[] c = new int[4];
        for (int i = 0; i < n; i++) c[SeasonFix1214Core.GiftTier((i + 0.5f) / n + delta, bad, age, trait, hasAge, hasTrait)]++;
        float[] s = new float[4];
        for (int j = 0; j < 4; j++) s[j] = (float)c[j] / n;
        return s;
    }

    static bool SharesAre(float[] s, float b, float a, float t, float m)
    {
        const float e = 0.0005f;
        return Near(s[0], b, e) && Near(s[1], a, e) && Near(s[2], t, e) && Near(s[3], m, e);
    }

    // EA's IsOccultWith*Chemistry clause: HasOccultType(None) is (types & 0) != 0
    static bool EaOccultWithHuman(int a, int b, int occult) { return ((a & occult) != 0 && (b & 0) != 0) || ((b & occult) != 0 && (a & 0) != 0); }

    // EA's DetermineHitChance, the part the fix moves: negatives counted on the target
    static float EaHit(float baseChance, float modTrait, int targetTraits, float modBuff, int targetBuffs) { return baseChance + modTrait * targetTraits + modBuff * targetBuffs; }

    static int Main()
    {
        // household gate
        Check(SeasonFix1214Core.Applies(true, false, false) && SeasonFix1214Core.Applies(true, true, false), "base switch: non-household Sims");
        Check(!SeasonFix1214Core.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(SeasonFix1214Core.Applies(true, true, true), "both switches: household Sims too");
        Check(!SeasonFix1214Core.Applies(false, true, true) && !SeasonFix1214Core.Applies(false, true, false), "hh switch alone does nothing");

        // 1. kissboothpay
        Check(SeasonFix1214Core.KissRedirect(true, false, true, true, 25), "NPC customer, selectable attendant: the +25 goes to the attendant");
        Check(!SeasonFix1214Core.KissRedirect(true, true, false, true, -25), "selectable customer pays (EA's -cost): untouched");
        Check(!SeasonFix1214Core.KissRedirect(true, false, false, true, 25), "NPC attendant: EA moves no money, nothing to redirect");
        Check(!SeasonFix1214Core.KissRedirect(false, false, true, true, 25), "another interaction's ModifyFunds: untouched");
        Check(!SeasonFix1214Core.KissRedirect(true, false, true, false, 25), "attendant no longer at the booth: untouched");
        Check(!SeasonFix1214Core.KissRedirect(true, false, true, true, 0), "zero: untouched");

        // 2. lovetesteroccult (bits as in OccultTypes: any distinct flags)
        const int vampire = 0x2, witch = 0x40, werewolf = 0x8;
        Check(!EaOccultWithHuman(vampire, 0, vampire) && !EaOccultWithHuman(0, witch, witch), "mutant (EA): vampire or witch with a human never matches");
        Check(SeasonFix1214Core.OccultWithHuman(vampire, 0, vampire) && SeasonFix1214Core.OccultWithHuman(0, vampire, vampire), "vampire + human: high chemistry, both orders");
        Check(SeasonFix1214Core.OccultWithHuman(witch, 0, witch) && SeasonFix1214Core.OccultWithHuman(0, witch, witch), "witch + human: low chemistry, both orders");
        Check(!SeasonFix1214Core.OccultWithHuman(vampire, werewolf, vampire) && !SeasonFix1214Core.OccultWithHuman(vampire, vampire, vampire), "vampire + another occult: no");
        Check(!SeasonFix1214Core.OccultWithHuman(0, 0, vampire) && !SeasonFix1214Core.OccultWithHuman(vampire, 0, witch), "two humans, or the other occult type: no");
        Check(SeasonFix1214Core.OccultWithHuman(vampire | witch, 0, witch), "a vampire witch with a human counts as a witch");

        // 3. giftodds: shipped bad 0.15, age 0.9, trait 0.25 (sum 1.3); code defaults 0.1 / 0.3 / 0.3
        float bad = 0.15f, age = 0.9f, trait = 0.25f;
        float k = SeasonFix1214Core.GiftScale(bad, age, trait);
        Check(Near(k, 1f / 1.3f, 0.00001f), "shipped shares: scale 1/1.3");
        Check(SeasonFix1214Core.GiftScale(0.1f, 0.3f, 0.3f) == 1f && SeasonFix1214Core.GiftScale(0.2f, 0.3f, 0.5f) == 1f, "shares that fit (<= 1): untouched");
        Check(SeasonFix1214Core.GiftScale(float.PositiveInfinity, 0f, 0f) == 1f && SeasonFix1214Core.GiftScale(float.NaN, 0f, 0f) == 1f, "infinite or NaN: left to EA");
        float fb = bad * k, fa = age * k, ft = trait * k;
        // child (has an age list), with / without a listed trait
        Check(SharesAre(Shares(bad, age, trait, 0f, true, true), 0.15f, 0.85f, 0f, 0f), "mutant (EA): child with a listed trait 15 bad / 85 toy / 0 trait / 0 general");
        Check(SharesAre(Shares(fb, fa, ft, 0f, true, true), 0.11538f, 0.69231f, 0.19231f, 0f), "fix: child with a listed trait 11.5 / 69.2 / 19.2 / 0");
        Check(SharesAre(Shares(fb, fa, ft, 0f, true, false), 0.11538f, 0.69231f, 0f, 0.19231f), "fix: child without one 11.5 / 69.2 / 0 / 19.2 general");
        // teen and older (no age list)
        Check(SharesAre(Shares(bad, age, trait, 0f, false, true), 0.15f, 0f, 0.85f, 0f), "mutant (EA): teen+ with a listed trait 15 bad / 85 trait");
        Check(SharesAre(Shares(bad, age, trait, 0f, false, false), 0.15f, 0f, 0f, 0.85f), "mutant (EA): teen+ without one 15 bad / 85 general");
        Check(SharesAre(Shares(fb, fa, ft, 0f, false, true), 0.11538f, 0f, 0.88462f, 0f), "fix: teen+ with a listed trait 11.5 / 88.5 trait");
        Check(SharesAre(Shares(fb, fa, ft, 0f, false, false), 0.11538f, 0f, 0f, 0.88462f), "fix: teen+ without one 11.5 / 88.5 general");
        // Lucky (+0.05) and Unlucky (-0.05), child with a listed trait
        Check(SharesAre(Shares(bad, age, trait, 0.05f, true, true), 0.10f, 0.90f, 0f, 0f), "mutant (EA): Lucky child 10 / 90");
        Check(SharesAre(Shares(fb, fa, ft, 0.05f, true, true), 0.06538f, 0.69231f, 0.19231f, 0.05f), "fix: Lucky child 6.5 / 69.2 / 19.2 / 5 general");
        Check(SharesAre(Shares(bad, age, trait, -0.05f, true, true), 0.20f, 0.80f, 0f, 0f), "mutant (EA): Unlucky child 20 / 80");
        Check(SharesAre(Shares(fb, fa, ft, -0.05f, true, true), 0.16538f, 0.69231f, 0.14231f, 0f), "fix: Unlucky child 16.5 / 69.2 / 14.2");
        Check(SharesAre(Shares(0.1f, 0.3f, 0.3f, 0f, true, true), 0.1f, 0.3f, 0.3f, 0.3f), "code defaults: 10 / 30 / 30 / 30, as the tunable comment says");

        // 3b. giftpileempty: EA's pick with nobody ready is out of range
        int none = 0;
        Check(SeasonFix1214Core.GiftNextIndex(false, -1, none) >= none, "mutant (EA): first open (the 30-minute alarm), list empty: index 0 of 0 (throws)");
        Check(SeasonFix1214Core.GiftNextIndex(true, -1, none) >= none, "mutant (EA): the last ready Sim cancelled (removed, not found): index 0 of 0 (throws)");
        Check(SeasonFix1214Core.GiftOpenSkip(0) && !SeasonFix1214Core.GiftOpenSkip(1), "fix: skip only an empty list");
        Check(SeasonFix1214Core.GiftNextIndex(true, -1, 1) == 0 && SeasonFix1214Core.GiftNextIndex(true, 0, 1) == 0 && SeasonFix1214Core.GiftNextIndex(true, 0, 2) == 1, "non-empty lists: EA's pick");

        // 4. snowdayoff
        Check(SeasonFix1214Core.SkippedSchoolEvent(true, false, true), "mutant (EA): snow day, no day off: \"skipped school\" sent");
        Check(SeasonFix1214Core.SnowDayOff(true, true, false), "fix: EA decided a snow day: take the day off");
        Check(!SeasonFix1214Core.SkippedSchoolEvent(true, true, true), "fix: with the day off the end alarm sends nothing (as on a holiday)");
        Check(!SeasonFix1214Core.SnowDayOff(false, true, false), "EA returned early (no Sim, no school day): a stale flag takes no day off");
        Check(!SeasonFix1214Core.SnowDayOff(true, false, false), "no snow day: nothing");
        Check(SeasonFix1214Core.SnowFlagHours(15f, 15f, 2f) > 2f && SeasonFix1214Core.SnowFlagHours(15f, 15f, 2f) < 2.1f, "at the end of school the flag stays for the two hours of EA's text");
        Check(SeasonFix1214Core.SnowFlagHours(17f, 15f, 2f) == 0f && SeasonFix1214Core.SnowFlagHours(18f, 15f, 2f) == 0f, "text over: the flag goes at once");
        Check(SeasonFix1214Core.SnowFlagToday(true, 7f, 9f, 15f, 2f) && SeasonFix1214Core.SnowFlagToday(true, 16.9f, 9f, 15f, 2f), "load on the snow day: the flag stays");
        Check(!SeasonFix1214Core.SnowFlagToday(false, 10f, 9f, 15f, 2f) && !SeasonFix1214Core.SnowFlagToday(true, 6.9f, 9f, 15f, 2f) && !SeasonFix1214Core.SnowFlagToday(true, 17f, 9f, 15f, 2f), "load on the weekend, before the decision or in the evening: an old flag goes");
        Check(!SeasonFix1214Core.SnowDayOff(true, true, true), "a day off already pending: no second one");

        // 5. snowballhitchance (shipped: base 50, -5 per negative trait, -5 per negative buff)
        Check(EaHit(50f, -5f, 1, -5f, 0) == 45f, "mutant (EA): a Clumsy target is harder to hit (45)");
        for (int at = 0; at <= 2; at++) for (int tt = 0; tt <= 2; tt++) for (int ab = 0; ab <= 1; ab++) for (int tb = 0; tb <= 1; tb++)
            Check(Near(SeasonFix1214Core.HitChance(EaHit(50f, -5f, tt, -5f, tb), -5f, at, tt, -5f, ab, tb), EaHit(50f, -5f, at, -5f, ab), 0.0001f),
                "fix: negatives read on the thrower (" + at + "," + tt + "," + ab + "," + tb + ")");
        Check(SeasonFix1214Core.HitChance(45f, -5f, 1, 1, -5f, 1, 1) == 45f, "same negatives on both: EA's number");

        // 6. insideoutsidespam: outside, 30 umbrella updates, inside, outside
        bool[] events = new bool[33];
        for (int i = 0; i < 31; i++) events[i] = false;
        events[31] = true; events[32] = false;
        int eaRolls = 0, fixRolls = 0, fixCalls = 0;
        bool seen = false, last = false;
        for (int i = 0; i < events.Length; i++)
        {
            if (!events[i]) eaRolls++;
            if (!SeasonFix1214Core.IoSkip(seen, last, events[i])) { fixCalls++; if (!events[i]) fixRolls++; }
            seen = true; last = events[i];
        }
        Check(eaRolls == 32, "mutant (EA): 32 allergy rolls for two trips outside");
        Check(fixCalls == 3 && fixRolls == 2, "fix: the listener runs on the three changes, 2 rolls");
        Check(!SeasonFix1214Core.IoSkip(false, false, false), "a Sim never seen: EA's listener runs");

        // 7. vaccinationfill: request 6, 2 sick NPCs routed
        int num = 6, routed = 2;
        Check(routed + num == 8, "mutant (EA): 6 more random NPCs, 8 routed for 6 places");
        Check(SeasonFix1214Core.VacSecond(num, routed) == 4 && routed + SeasonFix1214Core.VacSecond(num, routed) == num, "fix: 4 more, 6 routed");
        Check(SeasonFix1214Core.VacSecond(6, 0) == 6, "no sick NPC: the whole request, as EA");
        Check(SeasonFix1214Core.VacSecond(3, 5) == 0, "more routed than asked: 0, never negative");
        // the scoped route hook: which call of BringRandomSimsToSession it cuts, simulated as EA's method calls it
        Check(SeasonFix1214Core.VacPass(true, true, false) == 1, "the session's sick pass: recorded, count kept");
        Check(SeasonFix1214Core.VacPass(true, false, true) == 2, "the session's any-NPC pass: count cut");
        Check(SeasonFix1214Core.VacPass(false, true, false) == 0 && SeasonFix1214Core.VacPass(false, false, true) == 0, "another session's test: EA's call");
        Check(SeasonFix1214Core.VacPass(true, false, false) == 0, "another method of the session: EA's call");
        Check(SeasonFix1214Core.VacCall(1) == 1 && SeasonFix1214Core.VacCall(2) == 2, "calls counted: the first is recorded, the second cut, whatever test they bring");
        Check(SeasonFix1214Core.VacCall(0) == 0 && SeasonFix1214Core.VacCall(3) == 0, "a call EA's method does not make: EA's count");
        int[] asked = new int[2]; int calls = 0, recorded = 0;
        int[] routes = new int[] { 2, 4 };  // the sick pass routes 2 of 6; the any-NPC pass routes what it is asked
        int[] passes = new int[] { SeasonFix1214Core.VacCall(1), SeasonFix1214Core.VacCall(2) };
        for (int i = 0; i < 2; i++)
        {
            int n = passes[i] == 2 ? SeasonFix1214Core.VacSecond(6, recorded) : 6;
            asked[calls++] = n;
            if (passes[i] == 1) recorded = routes[i] < n ? routes[i] : n;
        }
        Check(asked[0] == 6 && asked[1] == 4 && recorded + asked[1] == 6, "simulated: sick pass asks 6, routes 2; any-NPC pass asks 4; 6 places filled");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
