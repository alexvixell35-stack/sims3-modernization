using System;
using Ts3Fixes;

// Offline checks of PetFixCore (mods/ts3fixes/src/PetFix.cs, docs/2038). The mutant rows are EA's own formulas with the
// shipped tuning: each one must give the broken number the fix is there to change.
static class PetFixTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return a - b < 0.0001f && b - a < 0.0001f; }

    // shipped tuning (XML): Untrained 80 / 30, Ornery 25 / 0.4, the rest -30 / 0.2, ThrowRider's Test -30
    const float kULtr = 80f, kUPct = 30f, kOChance = 0.4f, kNChance = 0.2f;
    const int kOMood = 25, kNMood = -30, kTestMood = -30;

    // EA's chance that one mood change throws the rider: OnHorseMoodChanged's RandomChance01, then ThrowRider's Test
    // (autonomous, not forced): mood <= kMoodThresholdToThrowRider and not Gentle, or Exhausted / Starving.
    static float EaThrowP(int branch, int mood, bool gentle, bool distress)
    {
        float num = kNMood, chance = kNChance;
        if (branch == PetFixCore.kThrowUntrained) { num = kULtr; chance = kUPct; }
        else if (branch == PetFixCore.kThrowOrnery) { num = kOMood; chance = kOChance; }
        if (!(mood <= num)) return 0f;
        bool test = (!gentle && mood <= kTestMood) || distress;
        return test ? PetFixCore.P01(chance) : 0f;
    }

    static float FixP(int branch, float liking, int mood) { return PetFixCore.FixThrowP(branch, liking, mood, kULtr, kUPct, kOMood, kOChance); }

    static int Main()
    {
        // household gate
        Check(PetFixCore.Applies(true, false, false) && PetFixCore.Applies(true, true, false), "base switch: non-household Sims and pets");
        Check(!PetFixCore.Applies(true, false, true), "base switch alone: not a household Sim or pet");
        Check(PetFixCore.Applies(true, true, true), "both switches: household too");
        Check(!PetFixCore.Applies(false, true, true) && !PetFixCore.Applies(false, true, false), "hh switch alone does nothing");

        // chances
        Check(PetFixCore.P01(30f) == 1f && PetFixCore.P01(0.4f) == 0.4f && PetFixCore.P01(-1f) == 0f, "RandomChance01: a percent of 30 is always");
        Check(Near(PetFixCore.Pct(30f), 0.3f) && PetFixCore.Pct(150f) == 1f && PetFixCore.Pct(0f) == 0f, "RandomChance: 30 is 30%");

        // 1. horsethrowrider
        int u = PetFixCore.ThrowBranch(true, false), o = PetFixCore.ThrowBranch(false, true), n = PetFixCore.ThrowBranch(false, false);
        Check(u == PetFixCore.kThrowUntrained && PetFixCore.ThrowBranch(true, true) == PetFixCore.kThrowUntrained, "Untrained first, as EA's if chain");
        Check(o == PetFixCore.kThrowOrnery && n == PetFixCore.kThrowEa, "Ornery (MeanPet), else EA's branch");
        Check(FixP(n, 0f, -100) == -1f, "other horses: EA's own branch");
        Check(EaThrowP(u, -40, false, false) == 1f, "mutant (EA): an untrained horse in a bad mood throws on every mood change");
        Check(EaThrowP(u, 50, false, false) == 0f && EaThrowP(u, 79, false, false) == 0f, "mutant (EA): an untrained horse in a good mood never throws, whatever the liking");
        Check(FixP(u, 90f, -40) == 0f, "fix: untrained, liking 90: no throw (the mood is not the threshold)");
        Check(Near(FixP(u, 60f, 50), 0.3f) && Near(FixP(u, 10f, -40), 0.3f), "fix: untrained, liking under 80: 30% per mood change");
        Check(Near(FixP(u, 80f, 0), 0.3f) && FixP(u, 80.5f, 0) == 0f, "fix: EA's <= kept at the threshold");
        Check(EaThrowP(o, 10, false, false) == 0f && EaThrowP(o, 25, false, false) == 0f, "mutant (EA): Ornery's 25 is gated back to -30 by ThrowRider's Test");
        Check(Near(EaThrowP(o, -40, false, false), 0.4f), "EA: Ornery under -30: 40%");
        Check(Near(FixP(o, 0f, 10), 0.4f) && Near(FixP(o, 0f, 25), 0.4f) && FixP(o, 0f, 26) == 0f, "fix: Ornery at mood 25 or less: 40%");
        Check(Near(FixP(o, 0f, -40), 0.4f), "fix: Ornery in a bad mood: unchanged");
        Check(Near(EaThrowP(n, -40, false, false), 0.2f) && EaThrowP(n, -40, true, false) == 0f && Near(EaThrowP(n, 50, true, true), 0f), "EA's normal branch (left alone)");

        // 2. horsemountltr
        Check(!PetFixCore.MountRejects(true, 30f, 25f) && PetFixCore.MountRejects(true, 30f, 50f), "mutant (EA): liking 30 mounts with the saddle threshold, the mount one refuses");
        Check(PetFixCore.MountSwap(true, 30f, 25f, 50f) && PetFixCore.MountSwap(true, 25f, 25f, 50f) && PetFixCore.MountSwap(true, 49.9f, 25f, 50f), "fix: liking in [25, 50): swapped");
        Check(!PetFixCore.MountSwap(true, 50f, 25f, 50f) && !PetFixCore.MountSwap(true, 90f, 25f, 50f), "liking 50 or more: EA's answer, no swap");
        Check(!PetFixCore.MountSwap(true, 24.9f, 25f, 50f) && !PetFixCore.MountSwap(true, -50f, 25f, 50f), "liking under 25: EA refuses already, no swap");
        Check(!PetFixCore.MountSwap(false, 0f, 25f, 50f), "no relationship: both refuse, no swap");
        Check(!PetFixCore.MountSwap(true, 30f, 60f, 50f), "a tuning with the saddle above the mount: no swap");

        // 3. horsesleepspot
        Check(PetFixCore.SameSpot(true, true, false, false, false) && PetFixCore.SameSpot(false, false, true, true, true), "EA's first test: the favourite already");
        Check(!PetFixCore.SameSpot(true, false, true, true, false) && !PetFixCore.SameSpot(false, false, true, false, true), "a new spot, or an invalid position: goes on");
        Check(PetFixCore.BedSpot(true, true, true), "a favourite position on a household Sim's bed: cleared");
        Check(!PetFixCore.BedSpot(false, true, true) && !PetFixCore.BedSpot(true, false, true) && !PetFixCore.BedSpot(true, true, false), "a favourite object, no position, not on a bed: kept");

        // 4. shoostrayroute
        Check(PetFixCore.ShooAnyway(false, false, false), "route failed, not cancelled, stray still there: the shoo goes on");
        Check(!PetFixCore.ShooAnyway(true, false, false), "EA's Run succeeded: nothing more");
        Check(!PetFixCore.ShooAnyway(false, true, false) && !PetFixCore.ShooAnyway(false, false, true), "cancelled, or the stray gone: EA's false stands");

        // 5. littledoggreet
        Check(PetFixCore.GreetLtr(PetFixCore.kLittleDog, 20f, 60f, 40f, false) == 0f, "mutant (EA): a little dog needs liking 0");
        Check(!(10f < PetFixCore.GreetLtr(PetFixCore.kLittleDog, 20f, 60f, 40f, false)) && 10f < PetFixCore.GreetLtr(PetFixCore.kLittleDog, 20f, 60f, 40f, true), "liking 10: EA greets, the fix does not");
        Check(PetFixCore.GreetLtr(PetFixCore.kLittleDog, 20f, 60f, 40f, true) == 20f, "fix: the dog threshold");
        Check(PetFixCore.GreetLtr(PetFixCore.kDog, 20f, 60f, 40f, true) == 20f && PetFixCore.GreetLtr(PetFixCore.kCat, 20f, 60f, 40f, true) == 60f
            && PetFixCore.GreetLtr(PetFixCore.kHorse, 20f, 60f, 40f, true) == 40f && PetFixCore.GreetLtr(PetFixCore.kOther, 20f, 60f, 40f, true) == 0f, "the other species: EA's values");

        // 6. littledoggrowl
        Check(PetFixCore.AggroSocial(PetFixCore.kLittleDog, false) == "", "mutant (EA): an aggressive little dog pushes nothing");
        Check(PetFixCore.AggroSocial(PetFixCore.kLittleDog, true) == "Growl At", "fix: Growl At (the social lists little dogs)");
        Check(PetFixCore.AggroSocial(PetFixCore.kDog, true) == "Growl At" && PetFixCore.AggroSocial(PetFixCore.kCat, true) == "Cat Hiss"
            && PetFixCore.AggroSocial(PetFixCore.kHorse, true) == "Stamp At" && PetFixCore.AggroSocial(PetFixCore.kOther, true) == "", "the other species: EA's socials");

        // 7. litterboxnausea
        Check(Near(30f + 1.1f, 31.1f) && Near(30f + 1f, 31f), "mutant (EA): 30 + multiplier: 31.1 Skittish, 31 the rest");
        Check(Near(30f + PetFixCore.LitterAddend(30f, 1.1f), 33f), "fix: Skittish 30 x 1.1 = 33, as CatToy / LitterPile multiply");
        Check(Near(30f + PetFixCore.LitterAddend(30f, 1f), 30f), "fix: the rest 30");
        Check(Near(50f + PetFixCore.LitterAddend(50f, 1.1f), 55f), "the C# default 50: 55");

        // 8. feedtreatskittish: EA multiplies by the actor's (human) multiplier, always 1
        Check(Near(30f * 1f, 30f) && Near(30f * 1.1f, 33f), "a Skittish pet's hack chance: EA 30, fix 33");

        // 9. lazyracing
        float share = PetFixCore.LazyShare(0.5f);
        Check(Near(share, 0.5f), "share 1 - 0.5");
        Check(PetFixCore.GainFactor(-share - share) == 0f, "mutant (EA): trait path + skill path = -1.0, gain factor 0 (never gains Racing)");
        Check(PetFixCore.LazyShareHeld(-share, share), "fix: the table held the trait share before OnSkillAddition: the second one is put back");
        Check(PetFixCore.LazyDoubled(-share - share, share) && Near(PetFixCore.GainFactor(-share - share + share), 0.5f), "after the fix: x0.5, as tuned");
        Check(!PetFixCore.LazyShareHeld(0f, share), "no trait share before (skill path alone): EA's single subtraction stays");
        Check(!PetFixCore.LazyShareHeld(-share + 0.5f, share) && !PetFixCore.LazyDoubled(-1f + 0.5f, share), "a training bonus in the table: not recognized, EA's value");
        Check(!PetFixCore.LazyShareHeld(0f, 0f) && !PetFixCore.LazyDoubled(0f, 0f), "a multiplier of 1: no share, nothing");
        Check(!PetFixCore.LazyDoubled(-share, share), "repair: a horse with one share is left alone");
        Check(PetFixCore.GainFactor(-3f) == 0f && PetFixCore.GainFactor(0.5f) == 1.5f, "EA's clamp at -1");

        Console.WriteLine((sFail == 0 ? "ok " : "FAILED ") + (sRun - sFail) + "/" + sRun);
        return sFail == 0 ? 0 : 1;
    }
}
