using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of SkillFixCore (mods/ts3fixes/src/SkillFix.cs, docs/2039). The mutant rows are EA's own behaviour:
// each one must give the broken number the fix is there to change.
static class SkillFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static List<float> L(params float[] a) { return new List<float>(a); }

    // A save writes the modifier as it is; the next load starts it from the file, the activity never runs its subtract.
    static float SavedAfterLoad(float modifier, float stripped) { return modifier - stripped; }

    // EA's Gardening.InitSkill: each DoSkillBoostFromPreviousSkill with a level above 0 sets the level
    static int EaGarden(int childGardening, int scouting)
    {
        int level = 0;
        if (childGardening > 0) level = childGardening;
        if (scouting > 0) level = scouting;
        return level;
    }

    static int Main()
    {
        // household gate
        Check(SkillFixCore.Applies(true, false, false) && SkillFixCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!SkillFixCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(SkillFixCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!SkillFixCore.Applies(false, true, true) && !SkillFixCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. activityboostsave: which changes are boosts
        Check(SkillFixCore.IsSiteAdd(0.5f, true, true), "gain inside a boost activity, its skill: a boost");
        Check(!SkillFixCore.IsSiteAdd(0.5f, false, true), "gain outside the activities (trait, buff): not a boost");
        Check(!SkillFixCore.IsSiteAdd(0.5f, true, false), "gain inside the activity on another skill (a buff): not a boost");
        Check(!SkillFixCore.IsSiteAdd(-0.5f, true, true) && !SkillFixCore.IsSiteAdd(0f, true, true), "a loss or zero is never a new boost");

        // 1. the matching loss takes the record back
        List<float> live = L(0.5f);
        Check(SkillFixCore.Consume(live, 0.5f) == 1 && live.Count == 0, "trainer ends: its 0.5 is taken back");
        live = L(0.5f);
        Check(SkillFixCore.Consume(live, 0.2f) == 0 && live.Count == 1, "a smaller buff loss on the same skill takes nothing");
        live = L(0.5f);
        Check(SkillFixCore.Consume(live, 0.7f) == 0 && live.Count == 1, "a larger buff loss takes nothing (no exact sum)");
        live = L(0.2f, 0.5f);
        Check(SkillFixCore.Consume(live, 0.5f) == 1 && live.Count == 1 && SkillFixCore.Near(live[0], 0.2f), "exact record first, not the first that fits");
        live = L(0.5f, 0.5f, 0.5f);
        Check(SkillFixCore.Consume(live, 0.5f) == 1 && live.Count == 2, "guitar gnome: EA takes one boost of three");
        Check(SkillFixCore.Consume(live, 1.0f) == 2 && live.Count == 0, "guitargnomeboost takes the other two in one call");
        Check(SkillFixCore.Consume(null, 0.5f) == 0 && SkillFixCore.Consume(L(0.5f), 0f) == 0, "nothing recorded or no loss: nothing");
        Check(SkillFixCore.Near(SkillFixCore.Sum(L(0.5f, 0.25f)), 0.75f) && SkillFixCore.Sum(null) == 0f, "sum of the live boosts");

        // 1. the save: mutant (EA) keeps the boost in the file, the fix takes it out first
        float baseMod = 0.5f, boost = 0.5f;  // an Athletic Sim with a personal trainer
        Check(SkillFixCore.Near(SavedAfterLoad(baseMod + boost, 0f), 1.0f), "mutant (EA): a save mid-session keeps x2.0 for good");
        Check(SkillFixCore.Near(SavedAfterLoad(baseMod + boost, SkillFixCore.Sum(L(boost))), baseMod), "fix: the file holds the Sim's own 0.5");
        Check(SkillFixCore.Near(SavedAfterLoad(baseMod + 3 * boost, 0f), 2.0f), "mutant (EA): three saves in three sessions stack (x3.0)");
        Check(SkillFixCore.ShapeStripOk(2f, 1f) && !SkillFixCore.ShapeStripOk(0.5f, 1f) && !SkillFixCore.ShapeStripOk(2f, 0f), "shape strip only where EA's clamp at 0 cannot bite");

        // 2. logiclevelinit
        Check(SkillFixCore.RunLevelOne(true, 3, 3) && SkillFixCore.RunLevelOne(true, 2, 2), "marked skill added at 2+: level-1 steps run");
        Check(!SkillFixCore.RunLevelOne(true, 1, 1), "added at 1: EA runs them itself");
        Check(!SkillFixCore.RunLevelOne(false, 4, 4), "a later level-up (not the add): nothing");
        Check(!SkillFixCore.RunLevelOne(true, 3, 4), "mark left by AddAutomaticSkill / robot override, real level-up 3 to 4: nothing");
        Check(SkillFixCore.TraitLines(0f) && SkillFixCore.TraitLines(0.00001f), "no trait share in the modifier yet: EA's trait lines run (once)");
        Check(!SkillFixCore.TraitLines(0.5f), "Genius share from the age-up trait pick already there: not again");
        Check(!SkillFixCore.TraitLines(-0.7f), "Absent-Minded share already there: not again");

        // 3. scoutgardenboost
        Check(EaGarden(5, 2) == 2, "mutant (EA): Scouting 2 overwrites Child Gardening 5");
        Check(SkillFixCore.GardenLevel(EaGarden(5, 2), 5, 10) == 5, "fix: Child Gardening 5 kept");
        Check(SkillFixCore.GardenLevel(EaGarden(2, 5), 2, 10) == 5, "Scouting higher: EA's 5 stays");
        Check(SkillFixCore.GardenLevel(EaGarden(0, 3), 0, 10) == 3 && SkillFixCore.GardenLevel(EaGarden(3, 0), 3, 10) == 3, "one source only: EA's level");
        Check(SkillFixCore.GardenLevel(2, 12, 10) == 10, "never above the skill's max");

        // 5. recipeteach
        List<string> recipes = new List<string>(new string[] { "Ratatouille", "Cobbler", "Ambrosia" });
        Check(SkillFixCore.KeepKnown(recipes, new List<string>(new string[] { "Cobbler" })) == 2 && recipes.Count == 1 && recipes[0] == "Cobbler", "only what the teacher knows");
        recipes = new List<string>(new string[] { "Ratatouille" });
        Check(SkillFixCore.KeepKnown(recipes, new List<string>()) == 1 && recipes.Count == 0, "teacher knows no book recipe: empty list (the social is not offered)");
        Check(SkillFixCore.KeepKnown(null, new List<string>()) == 0, "no list: nothing");

        // 7. partyguestdup: EA's count with the top-up
        List<string> cand = new List<string>(new string[] { "A", "B" });  // GetCandidateNpcGuests: Sims with a relationship
        string[] hosts = { "H", "A", "C" };                               // candidate hosts after the host, A has a relationship
        int eaCount = cand.Count, fixCount = cand.Count;
        for (int i = 1; i < hosts.Length; i++)
        {
            bool rel = cand.Contains(hosts[i]);
            eaCount++;
            if (!SkillFixCore.GuestDup(true, true, rel)) fixCount++;
        }
        Check(eaCount == 4, "mutant (EA): A counted twice, 4 toward the minimum");
        Check(fixCount == 3, "fix: 3 distinct guests");
        Check(!SkillFixCore.GuestDup(false, true, true), "outside the top-up (party arrival, celebrity pick): EA's answer");
        Check(!SkillFixCore.GuestDup(true, false, true), "EA said no: no");

        // 8. rockbandtravel
        Check(SkillFixCore.TakeGigStats(true, true, true), "band skill back from a trip with its gig table: taken");
        Check(!SkillFixCore.TakeGigStats(true, true, false) && !SkillFixCore.TakeGigStats(false, true, true), "no table, or not the band skill: EA's merge only");

        Console.WriteLine("skillfix self-check: " + (sRun - sFail) + "/" + sRun + " rows pass");
        return sFail == 0 ? 0 : 1;
    }
}
