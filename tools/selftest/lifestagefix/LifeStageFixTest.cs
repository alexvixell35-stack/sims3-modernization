using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of LifeStageFixCore (mods/ts3fixes/src/LifeStageFix.cs, docs/2037). The mutant rows are EA's own code:
// each one must give the broken result the fix is there to change. Numbers are the shipped tuning (docs/2037).
static class LifeStageFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Same(bool[] a, bool[] b)
    {
        if (a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    // EA's AgingState.ExtendElderLifeSpan for an elder
    static float EaExtend(float before, float daysAsElder, float min, float days)
    {
        float ext = before;
        if (min < daysAsElder) ext = daysAsElder - min;
        return ext + days;
    }

    // EA's AgingManager.SetAgingLengthFromOptions for a set option
    static float EaPetYears(uint days, float daysPerYear) { return (float)Math.Round(days / daysPerYear, 1); }

    static int Main()
    {
        // household gate
        Check(LifeStageFixCore.Applies(true, false, false) && LifeStageFixCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!LifeStageFixCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(LifeStageFixCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!LifeStageFixCore.Applies(false, true, true) && !LifeStageFixCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. resurrectmarryable
        Check(LifeStageFixCore.MarryAfterGhost(false, false), "mutant (EA): alive after GhostToSim, Marryable still off: set");
        Check(!LifeStageFixCore.MarryAfterGhost(false, true), "already marryable: untouched");
        Check(!LifeStageFixCore.MarryAfterGhost(true, false), "still a ghost: untouched");
        Check(LifeStageFixCore.StuckUnmarryable(true, true, true, false, true, false, false), "living adult, contactable, not marryable: counted");
        Check(!LifeStageFixCore.StuckUnmarryable(true, true, true, true, true, false, false), "marryable: not counted");
        Check(!LifeStageFixCore.StuckUnmarryable(false, true, true, false, false, false, false), "dead (both flags off): not counted");
        Check(!LifeStageFixCore.StuckUnmarryable(true, true, true, false, false, false, false), "Bonehilda, Grim Reaper, tutorial NPC (not contactable): not counted");
        Check(!LifeStageFixCore.StuckUnmarryable(true, true, true, false, true, true, false), "Time Traveler service Sim: not counted");
        Check(!LifeStageFixCore.StuckUnmarryable(true, true, true, false, true, false, true), "genie (in the lamp): not counted");
        Check(!LifeStageFixCore.StuckUnmarryable(true, false, true, false, true, false, false) && !LifeStageFixCore.StuckUnmarryable(true, true, false, false, true, false, false), "pet or teen and younger: not counted");

        // 2. npcageoccult (old baby, old teen, new toddler, new teen, new teen or above, vampire, mermaid)
        const int V = LifeStageFixCore.kVampire, VO = LifeStageFixCore.kVampireOutfit, M = LifeStageFixCore.kMermaid, T = LifeStageFixCore.kTail;
        Check(LifeStageFixCore.OccultSteps(true, false, true, false, false, true, false) == (V | VO), "vampire baby to toddler: re-added with its outfit");
        Check(LifeStageFixCore.OccultSteps(false, true, false, false, true, true, false) == V, "vampire teen to young adult: re-added, no outfit");
        Check(LifeStageFixCore.OccultSteps(false, false, false, true, true, true, false) == 0, "vampire child to teen: nothing (as EA's AgeUp)");
        Check(LifeStageFixCore.OccultSteps(false, false, false, true, true, false, true) == (M | T), "mermaid child to teen: re-added and a tail");
        Check(LifeStageFixCore.OccultSteps(true, false, true, false, false, false, true) == M, "mermaid baby to toddler: re-added, no tail");
        Check(LifeStageFixCore.OccultSteps(false, true, false, false, true, false, true) == T && LifeStageFixCore.OccultSteps(false, false, false, false, true, false, true) == T, "mermaid teen and older: a new tail each age");
        Check(LifeStageFixCore.OccultSteps(false, false, false, false, false, false, true) == 0, "mermaid toddler to child: nothing");
        Check(LifeStageFixCore.OccultSteps(false, true, false, false, true, true, true) == (V | T), "vampire mermaid teen to young adult: both");
        Check(LifeStageFixCore.OccultSteps(true, true, true, true, true, false, false) == 0, "no occult: nothing");

        // 3. twingenderdraw
        bool eaSame = true, fixMatches = true, fixKeepsPlain = true, anyDiffer = false, eaTripSame = true, fixTripMatches = true;
        for (int seed = 1; seed <= 400; seed++)
        {
            bool[] plain = LifeStageFixCore.Births(seed, 2, false, 0.0, false);
            bool[] eaRev = LifeStageFixCore.Births(seed, 2, true, 0.0, false);
            bool[] fixRev = LifeStageFixCore.Births(seed, 2, true, 0.0, true);
            if (eaRev[0] != eaRev[1]) eaSame = false;
            if (!Same(fixRev, plain)) fixMatches = false;
            if (!Same(LifeStageFixCore.Births(seed, 2, false, 0.0, true), plain)) fixKeepsPlain = false;
            if (fixRev[0] != fixRev[1]) anyDiffer = true;
            bool[] eaTrip = LifeStageFixCore.Births(seed, 3, true, 0.1, false);
            if (eaTrip[0] != eaTrip[1]) eaTripSame = false;
            if (!Same(LifeStageFixCore.Births(seed, 3, true, 0.1, true), LifeStageFixCore.Births(seed, 3, false, 0.1, false))) fixTripMatches = false;
        }
        Check(eaSame, "mutant (EA): after a reveal, twins are always the same sex (400 seeds)");
        Check(eaTripSame, "mutant (EA): after a reveal, triplets 1 and 2 are always the same sex");
        Check(fixMatches && fixTripMatches, "fix: after a reveal, every baby is the one it would be without the reveal");
        Check(fixKeepsPlain, "fix: no reveal, the births are EA's");
        Check(anyDiffer, "fix: revealed twins can differ in sex");
        Check(LifeStageFixCore.TwinSkip(true) && !LifeStageFixCore.TwinSkip(false), "a draw is used up only while a gender is set");

        // 4. lifefruitextend (elder minimum 10 days)
        Check(EaExtend(3f, 12f, 10f, 1f) == 3f, "mutant (EA): 3 days stored, 12 days as elder, one fruit: 3 (the fruit is lost)");
        Check(LifeStageFixCore.FruitExtension(3f, EaExtend(3f, 12f, 10f, 1f), 1f) == 4f, "fix: 3 stored + 1 = 4");
        Check(LifeStageFixCore.FruitExtension(0f, EaExtend(0f, 12f, 10f, 1f), 1f) == 3f, "past the minimum with no extension: EA's 2 + 1 kept");
        Check(LifeStageFixCore.FruitExtension(3f, EaExtend(3f, 8f, 10f, 1f), 1f) == 4f, "before the minimum: EA's sum");
        float e = 0f;
        for (int i = 0; i < 3; i++) e = LifeStageFixCore.FruitExtension(e, EaExtend(e, 12f, 10f, 1f), 1f);
        Check(e == 5f && EaExtend(EaExtend(EaExtend(0f, 12f, 10f, 1f), 12f, 10f, 1f), 12f, 10f, 1f) == 3f, "three fruits on one day: EA 3, fixed 5");
        Check(LifeStageFixCore.FruitExtension(float.NaN, 7f, 1f) == 7f, "no value before: EA's");

        // 5. tripregnancymerge: EA's ExportContent fields minus those StartFromMerge / MergeData already copy
        string[] exported = { "DadDescriptionId", "mHourOfPregnancy", "mRandomGenSeed", "mGender", "mCurrentMoodScore", "mPregnancyScore",
            "mMultipleBabiesMultiplier", "mDoctorAdviceGivenBonus", "mBabySexOffset", "mMomDeathType", "mDadDeathType", "mForcedTrait",
            "mMomWasGhostFromPotion", "mDadWasGhostFromPotion", "mChanceOfRandomOccultMutation" };
        List<string> eaCopies = new List<string>(new string[] { "DadDescriptionId", "mDadDeathType", "mHourOfPregnancy", "mPregnancyScore",
            "mDoctorAdviceGivenBonus", "mBabySexOffset", "mChanceOfRandomOccultMutation" });
        List<string> left = new List<string>();
        foreach (string f in exported) if (!eaCopies.Contains(f)) left.Add(f);
        List<string> copy = new List<string>(LifeStageFixCore.kMergeCopy);
        bool sameSet = left.Count == copy.Count;
        foreach (string f in left) if (!copy.Contains(f)) sameSet = false;
        Check(sameSet, "the copy list is exactly what ExportContent carries and EA leaves behind");
        Check(!copy.Contains("mDadOccultType") && !copy.Contains("mMomOccultType"), "occult types are not exported: the dad's comes from his description");

        // 6. supervampelder
        Check(LifeStageFixCore.SuperVampKeep(true, true), "Super Vampire elder: not old enough");
        Check(!LifeStageFixCore.SuperVampKeep(true, false) && !LifeStageFixCore.SuperVampKeep(false, true), "other elders, younger Super Vampires: EA's method");

        // 7. petaginground
        Check(EaPetYears(2u, 75f) == 0f && EaPetYears(3u, 75f) == 0f, "mutant (EA): Epic, a 2 or 3 day stage rounds to 0 years");
        Check(LifeStageFixCore.PetRoundOff(2u, 2f / 75f) && LifeStageFixCore.PetRoundOff(3u, 3f / 75f), "Epic, 2 or 3 days: set again unrounded");
        Check(Math.Abs(EaPetYears(4u, 75f) * 75f - 4f) > 3f && LifeStageFixCore.PetRoundOff(4u, 4f / 75f), "Epic, 4 days: EA makes 7.5 days");
        Check(!LifeStageFixCore.PetRoundOff(7u, 7f / 7f) && !LifeStageFixCore.PetRoundOff(3u, 3f / 15f), "Normal 7 days, Long 3 days: already exact");
        Check(!LifeStageFixCore.PetRoundOff(0u, 0f), "option 0: EA's default stays");

        // 9. lifespantext (shipped elder death chances: 30, 20, 14, 6, 3 per day)
        Check(LifeStageFixCore.DaysToHalf(30f) == 2 && LifeStageFixCore.DaysToHalf(20f) == 4 && LifeStageFixCore.DaysToHalf(14f) == 5, "Short, Medium, Normal: 2, 4, 5 days to half");
        Check(LifeStageFixCore.DaysToHalf(6f) == 12 && LifeStageFixCore.DaysToHalf(3f) == 23, "Long, Epic: 12, 23 days to half");
        Check(LifeStageFixCore.DaysToHalf(0f) == -1 && LifeStageFixCore.DaysToHalf(float.NaN) == -1 && LifeStageFixCore.DaysToHalf(100f) == 1, "0 or NaN: no answer; 100: one day");
        Check(LifeStageFixCore.LoopDays(14f) == 1 && LifeStageFixCore.LoopDays(3f) == 1 && LifeStageFixCore.LoopDays(0.14f) == 5, "mutant (EA): the percent read as a fraction ends the loop after one day");
        Check(LifeStageFixCore.LifespanDays(965f, 14f, 3f) == 987f, "Epic asked while Normal is live: minimum 964 + 23, not + 1");
        Check(LifeStageFixCore.LifespanDays(26f, 3f, 30f) == 27f, "Short asked while Epic is live: minimum 25 + 2");
        Check(LifeStageFixCore.LifespanDays(91f, 14f, 14f) == 95f, "the live level is off too: minimum 90 + 5");
        Check(LifeStageFixCore.LifespanDays(91f, 0f, 14f) == 91f && LifeStageFixCore.LifespanDays(91f, 14f, 0f) == 91f, "a chance of 0: EA's");
        Check(LifeStageFixCore.LifespanDays(91f, 100f, 100f) == 91f, "a chance of 100: one day either way, EA's");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
