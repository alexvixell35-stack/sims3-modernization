using System;
using Ts3Fixes;

// Offline checks of LeftoversCore (mods/ts3fixes/src/Leftovers.cs, docs/2033). The mutant rows are EA's own chain:
// each one must give the dead arm the fix is there to change.
static class LeftoversTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    // EA's else-if chain in Relationship.ConsiderLearningAboutTargetSim: 1 partner, 2 target traits, 3 target increased
    // effectiveness, 4 target reduced effectiveness, 5 random trait, 0 none. `skip` = the fix hides the list.
    static int Arm(bool partner, bool hasList, bool skip, bool increased, bool reduced, bool learnRandom)
    {
        if (partner) return 1;
        if (hasList && !skip) return 2;
        if (increased) return 3;
        if (reduced) return 4;
        if (learnRandom) return 5;
        return 0;
    }

    static int Fixed(bool partner, bool hasList, int positives, bool increased, bool reduced, bool learnRandom)
    {
        return Arm(partner, hasList, LeftoversCore.SkipTargetArm(partner, hasList, positives), increased, reduced, learnRandom);
    }

    static int Main()
    {
        // household gate
        Check(LeftoversCore.Applies(true, false, false) && LeftoversCore.Applies(true, true, false), "base switch: non-household Sims");
        Check(!LeftoversCore.Applies(true, false, true), "base switch alone: not a household Sim (the active Sim is one)");
        Check(LeftoversCore.Applies(true, true, true), "both switches: household Sims too");
        Check(!LeftoversCore.Applies(false, true, true) && !LeftoversCore.Applies(false, true, false), "hh switch alone does nothing");
        Check(!LeftoversCore.Applies(false, false, false), "both off: nothing");

        // the rule
        Check(LeftoversCore.SkipTargetArm(false, true, 0), "empty list (<Trait /> or x only): skipped");
        Check(!LeftoversCore.SkipTargetArm(false, true, 1), "one positive entry: EA's arm stays");
        Check(!LeftoversCore.SkipTargetArm(false, true, 3), "three positive entries: EA's arm stays");
        Check(!LeftoversCore.SkipTargetArm(false, false, 0), "null list: EA already goes on, nothing to hide");
        Check(!LeftoversCore.SkipTargetArm(true, true, 0), "partner rule: the partner arm comes first, untouched");
        Check(LeftoversCore.SkipTargetArm(false, true, -1), "a bad count is treated as none");

        // mutants: EA's chain with the list as the loader leaves it
        Check(Arm(false, true, false, false, false, true) == 2, "mutant (EA): Chat Friendly <Trait />, random-trait RHS: the empty arm 2");
        Check(Arm(false, true, false, false, true, false) == 2, "mutant (EA): Deep Conversation remY=AcceptingOfSocials: the empty arm 2");
        Check(Arm(false, true, false, true, false, true) == 2, "mutant (EA): y=AcceptingOfSocials and random trait: the empty arm 2");

        // fixed: the later arms run
        Check(Fixed(false, true, 0, false, false, true) == 5, "fixed: Chat Friendly reaches the random-trait arm");
        Check(Fixed(false, true, 0, false, true, false) == 4, "fixed: remY reaches the reduced-effectiveness arm");
        Check(Fixed(false, true, 0, true, true, true) == 3, "fixed: y first, EA's order kept");
        Check(Fixed(false, true, 0, false, false, false) == 0, "fixed: nothing else to learn, no arm");
        Check(Fixed(false, true, 1, true, true, true) == 2, "fixed: y=DislikesChildren keeps EA's target-trait arm");
        Check(Fixed(true, true, 0, true, true, true) == 1, "fixed: partner rule keeps EA's partner arm");
        Check(Fixed(false, false, 0, false, false, true) == 5, "fixed: a general rule (null list) as EA had it");

        Console.WriteLine("leftovers: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
