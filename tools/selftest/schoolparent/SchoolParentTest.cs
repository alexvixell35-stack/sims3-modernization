using System;
using System.Collections.Generic;
using Ts3Fixes;

// Offline checks of SchoolParentCore (mods/ts3fixes/src/SchoolParent.cs, docs/2046). The mutant rows are EA's own formulas:
// each one must give the broken result the fix is there to change.
static class SchoolParentTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's TraitManager.CanAddTrait(ulong) for a plain (non-reward, age-flagged) trait: not owned, no set conflict, slots not full
    static bool EaCanAdd(int visible, int maxForAge, bool owned, bool setConflict) { return !owned && !setConflict && !(visible >= maxForAge); }

    // One boarding-school trait step on a student: `school` traits, `conflictsWith` = the school trait that shares a set with
    // the offensive trait (-1 none). EA filters before the removal, the fix after it. Returns the school trait added, or -1.
    static int Step(bool fix, int visible, int max, int[] school, int conflictsWith)
    {
        List<int> candidates = new List<int>();
        int seen = fix ? visible - 1 : visible;  // the fix takes the offensive trait off first
        foreach (int t in school)
        {
            if (EaCanAdd(seen, max, false, !fix && t == conflictsWith)) candidates.Add(t);
        }
        if (candidates.Count == 0) return -1;
        bool added = fix || visible < max;  // EA's AddElement refuses on full slots as well
        if (fix && SchoolParentCore.BoardingPutBack(candidates.Count, added)) return -1;
        return added ? candidates[0] : -1;
    }

    // EA's child recital branch at max skill (AfterschoolActivity.cs:1015): HasHadRecitalOffered is not tested
    static bool EaRecitalAtMax(bool teenFlag, bool child, int level, int maxLevel) { return !teenFlag && child && level >= maxLevel; }

    // EA's School.RegularWorkDayEndAlarmHandler notices over a run of school days, with or without the re-arm.
    static int FailNotices(float[] perf, float thresholdF, bool fix)
    {
        bool warned = false;
        int n = 0;
        foreach (float p in perf)
        {
            if (!warned && p <= thresholdF) { n++; warned = true; }
            if (fix && SchoolParentCore.RearmFailing(warned, p, thresholdF)) warned = false;
        }
        return n;
    }

    static int HonorNotices(int[] streak, int needed, bool fix)
    {
        bool shown = false;
        int n = 0;
        foreach (int s in streak)
        {
            if (!shown && s >= needed) { n++; shown = true; }
            if (fix && SchoolParentCore.RearmHonor(shown, s, needed)) shown = false;
        }
        return n;
    }

    static int Main()
    {
        // household gate
        Check(SchoolParentCore.Applies(true, false, false) && SchoolParentCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!SchoolParentCore.Applies(true, false, true), "base switch alone: not a household Sim");
        Check(SchoolParentCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!SchoolParentCore.Applies(false, true, true) && !SchoolParentCore.Applies(false, true, false), "hh switch alone does nothing");

        // 1. boardingtraitswap
        int[] school = { 11, 12, 13 };
        Check(Step(false, 3, 3, school, -1) == -1, "mutant (EA): a child with 3 of 3 traits gets no school trait");
        Check(Step(false, 4, 4, school, -1) == -1, "mutant (EA): a teen with 4 of 4 traits gets no school trait");
        Check(Step(true, 3, 3, school, -1) == 11 && Step(true, 4, 4, school, -1) == 11, "fix: the offensive trait goes, a school trait comes");
        Check(Step(false, 2, 3, school, -1) == 11 && Step(true, 2, 3, school, -1) == 11, "a free slot: EA and the fix agree");
        Check(Step(false, 2, 3, new int[] { 12 }, 12) == -1 && Step(true, 3, 3, new int[] { 12 }, 12) == 12, "Slob -> Neat: EA rejects the trait that conflicts with the one it removes, the fix does not");
        Check(SchoolParentCore.BoardingUnderCap(true, 0, 1) && SchoolParentCore.BoardingUnderCap(false, 0, 1), "no swap yet: under EA's cap");
        Check(!SchoolParentCore.BoardingUnderCap(false, 1, 1) && !SchoolParentCore.BoardingUnderCap(false, 2, 0), "cap reached (or 0): no swap, as EA");
        Check(SchoolParentCore.BoardingPutBack(0, false) && SchoolParentCore.BoardingPutBack(2, false), "nothing left or AddElement refused: the trait goes back (EA's else)");
        Check(!SchoolParentCore.BoardingPutBack(1, true), "school trait added: the offensive trait stays off");

        // 2. forgivedecay
        float left = 80f - 50f;
        Check(SchoolParentCore.TroubleLeft(left, 12f, 40f) == 0f, "mutant (EA): stamp at tick 0, day 40 of the game: the 30 points left vanish");
        Check(SchoolParentCore.TroubleLeft(left, 12f, 0.5f) == 24f, "mutant (EA): even on day 0.5 of a new game 6 points go at once");
        Check(SchoolParentCore.ForgiveStamp(left, 0L), "points left and the stamp at 0: stamped now");
        Check(SchoolParentCore.TroubleLeft(left, 12f, 0f) == 30f && SchoolParentCore.TroubleLeft(left, 12f, 1f) == 18f, "fix: 30 left, 18 a day later (the tunable's 12 a day)");
        Check(SchoolParentCore.TroubleLeft(left, 12f, 3f) == 0f, "fix: gone after 3 days, never below 0");
        Check(!SchoolParentCore.ForgiveStamp(0f, 0L), "no points left: nothing to stamp (EA's 0 is harmless)");
        Check(!SchoolParentCore.ForgiveStamp(10f, 5000L), "a stamp that is not 0: left alone");
        Check(SchoolParentCore.TroubleLeft(0f, 12f, 99f) == 0f && SchoolParentCore.TroubleLeft(-1f, 12f, 1f) == -1f, "0 or below: EA reads it as it is");

        // 3. recitalreoffer (EA's branches without the offered test are the mutant)
        Check(SchoolParentCore.RecitalAtMaxSkill(false, true, false, 5, 5), "child, maxed skill, nothing offered yet: EA's recital");
        Check(!SchoolParentCore.RecitalAtMaxSkill(false, true, true, 5, 5), "fix: offered once, not again");
        Check(!SchoolParentCore.RecitalAtMaxSkill(false, true, false, 4, 5) && !SchoolParentCore.RecitalAtMaxSkill(false, false, false, 5, 5), "skill under max, or a teen: not this branch");
        Check(SchoolParentCore.RecitalBeforeAgeUp(false, false, true, 2f, 3f) && !SchoolParentCore.RecitalBeforeAgeUp(false, true, true, 2f, 3f), "age-up near: offered once");
        Check(!SchoolParentCore.RecitalBeforeAgeUp(false, false, false, 2f, 3f) && !SchoolParentCore.RecitalBeforeAgeUp(false, false, true, 3.1f, 3f), "aging off or not near yet: not this branch");
        Check(!SchoolParentCore.RecitalBeforeAgeUp(true, false, true, 2f, 3f) && !SchoolParentCore.RecitalBeforeAgeUp(true, true, true, 2f, 3f), "a teen with any recital offered: EA's own flag, the fix adds nothing");
        int ea = 0, fx = 0;
        bool fxOffered = false;
        for (int day = 0; day < 5; day++)  // a maxed child who rejects the recital every time: the flag is set, the opportunity is not active
        {
            if (EaRecitalAtMax(false, true, 5, 5)) ea++;
            if (SchoolParentCore.RecitalAtMaxSkill(false, true, fxOffered, 5, 5)) { fx++; fxOffered = true; }
        }
        Check(ea == 5, "mutant (EA): five school days, five recital offers");
        Check(fx == 1, "fix: one offer");

        // 4. playdatepair
        Check(SchoolParentCore.LikingOk(false, 0f, 15f), "children who never met: allowed (EA's null test)");
        Check(!SchoolParentCore.LikingOk(true, 14.9f, 15f) && SchoolParentCore.LikingOk(true, 15f, 15f), "liking under the threshold: no; at it: yes");
        bool eaHate = SchoolParentCore.LikingOk(false, 0f, 15f);  // EA reads our child vs the other parent (never met)
        bool fxHate = SchoolParentCore.LikingOk(true, -50f, 15f);  // the fix reads the two children (-50)
        Check(eaHate && !fxHate, "mutant (EA): children at -50 get a play date because the child never met the other parent");
        bool eaLike = SchoolParentCore.LikingOk(true, -20f, 15f);  // our child dislikes the other parent
        bool fxLike = SchoolParentCore.LikingOk(true, 40f, 15f);   // but likes the other child
        Check(!eaLike && fxLike, "mutant (EA): friends at 40 get none because the child dislikes the other parent");
        Check(SchoolParentCore.PlayDateChild(true, true), "a human child of another household: a play-date child");
        Check(!SchoolParentCore.PlayDateChild(true, false), "a puppy, kitten or foal (age Child, not human): not a play-date child");
        Check(!SchoolParentCore.PlayDateChild(false, true), "a human teen: not a play-date child");
        Check(SchoolParentCore.PlayDateDead(true, false, true, true, false), "ghost fix off or not there: a ghost is dead, as EA has it");
        Check(!SchoolParentCore.PlayDateDead(true, true, true, true, false), "ghost fix on: a playable ghost gets play dates");
        Check(SchoolParentCore.PlayDateDead(true, true, true, false, false) && SchoolParentCore.PlayDateDead(true, true, true, true, true) && SchoolParentCore.PlayDateDead(true, true, false, true, false), "graveyard ghosts and the dead stay dead");
        Check(!SchoolParentCore.PlayDateDead(false, true, false, true, false), "the living are not dead");
        bool eaPet = true;  // EA's branch-1 test on a puppy: `.Child` only
        Check(eaPet && !SchoolParentCore.PlayDateChild(true, false), "mutant (EA): a neighbour's puppy passes EA's `.Child` test and its dog parent rings");

        // 5. schoolwarnreset (shipped tuning: F at -90 or below, 3 days with an A)
        float[] perf = { -95f, -95f, -50f, -95f, -92f };
        Check(FailNotices(perf, -90f, false) == 1, "mutant (EA): two failing spells, one notice");
        Check(FailNotices(perf, -90f, true) == 2, "fix: one notice per failing spell, none while it lasts");
        Check(!SchoolParentCore.RearmFailing(true, -90f, -90f) && SchoolParentCore.RearmFailing(true, -89.9f, -90f), "exactly at F still fails (EA's <=)");
        Check(!SchoolParentCore.RearmFailing(false, 50f, -90f), "never warned: nothing to clear");
        int[] streak = { 1, 2, 3, 4, 0, 1, 2, 3 };
        Check(HonorNotices(streak, 3, false) == 1, "mutant (EA): two honor-roll streaks, one notice");
        Check(HonorNotices(streak, 3, true) == 2, "fix: one notice per streak");
        Check(!SchoolParentCore.RearmHonor(true, 3, 3) && !SchoolParentCore.RearmHonor(true, 7, 3) && SchoolParentCore.RearmHonor(true, 0, 3), "streak still on: kept; broken: re-armed");

        // 6. dreammanagerfirst
        Check(SchoolParentCore.DreamUseNew(true, false, true), "EA made the manager and returned null: the new one");
        Check(!SchoolParentCore.DreamUseNew(true, true, true), "EA's null for a Sim that cannot dream (old manager kept): stays null");
        Check(!SchoolParentCore.DreamUseNew(false, false, true) && !SchoolParentCore.DreamUseNew(true, false, false), "EA returned one, or made none: EA's answer");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
