using System;
using Ts3Fixes;

// Offline checks of WishContentCore (wish content fixes, docs/923): what each switch changes against EA's answer.
static class WishContentTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // wishlikingempty
        Check(WishContentCore.LikingAsAny(true, true, 0), "on, empty list: read as any");
        Check(!WishContentCore.LikingAsAny(false, true, 0), "off, empty list: EA's empty list");
        Check(!WishContentCore.LikingAsAny(true, true, 2), "on, list with types: left alone");
        Check(!WishContentCore.LikingAsAny(true, false, 0), "on, no list (already any): left alone");

        // wishfortunebranch: EA's checks test the other wish's branch
        Check(WishContentCore.FortuneCheckBranch(false, true) == WishContentCore.kMystic, "off: Scam Artist wish checks Mystic (EA)");
        Check(WishContentCore.FortuneCheckBranch(false, false) == WishContentCore.kScamArtist, "off: Mystic wish checks ScamArtist (EA)");
        Check(WishContentCore.FortuneCheckBranch(true, true) == WishContentCore.kScamArtist, "on: Scam Artist wish checks ScamArtist");
        Check(WishContentCore.FortuneCheckBranch(true, false) == WishContentCore.kMystic, "on: Mystic wish checks Mystic");

        // wishfightwinner: (actorWonFight, wasRecipient)
        Check(WishContentCore.OwnerWonFight(true, false), "attacker's copy, attacker won: owner won");
        Check(!WishContentCore.OwnerWonFight(false, false), "attacker's copy, attacker lost: owner lost");
        Check(!WishContentCore.OwnerWonFight(true, true), "attacked Sim's copy, attacker won: owner lost");
        Check(WishContentCore.OwnerWonFight(false, true), "attacked Sim's copy, attacker lost: owner won");
        Check(WishContentCore.FightWon(false, true, true), "off: attacked and lost counts as a win (EA's bug)");
        Check(!WishContentCore.FightWon(false, false, true), "off: attacked and won counts as a loss (EA's bug)");
        Check(!WishContentCore.FightWon(true, true, true), "on: attacked and lost is a loss");
        Check(WishContentCore.FightWon(true, false, true), "on: attacked and won is a win");
        Check(WishContentCore.FightWon(true, true, false) == WishContentCore.FightWon(false, true, false), "attacker's copy: same answer on and off");

        // wishcaninelittle: (bigDogFriends, allDogFriends, needed)
        Check(!WishContentCore.CanineComplete(false, 1, 3, 3), "off: little dogs do not count in EA's check");
        Check(WishContentCore.CanineComplete(true, 1, 3, 3), "on: little dogs count, as in the completion");
        Check(WishContentCore.CanineComplete(false, 3, 3, 3) && WishContentCore.CanineComplete(true, 3, 3, 3), "enough big dogs: complete on and off");
        Check(!WishContentCore.CanineComplete(true, 1, 2, 3), "on: not enough dogs of any size");

        // wishfashionadvice
        Check(WishContentCore.SendFashionAdvice(true, true, true), "on, fashion advice, both Sims: send");
        Check(!WishContentCore.SendFashionAdvice(false, true, true), "off: not sent (EA)");
        Check(!WishContentCore.SendFashionAdvice(true, false, true), "a subclass (bad makeover): not sent");
        Check(!WishContentCore.SendFashionAdvice(true, true, false), "a Sim missing: not sent");

        // wishgolfrange: (wishHasTee, sameTee)
        Check(WishContentCore.GolfCounts(false, true, false), "off: a record at another tee counts (EA)");
        Check(!WishContentCore.GolfCounts(true, true, false), "on: a record at another tee does not count");
        Check(WishContentCore.GolfCounts(true, true, true), "on: a record at the wish's tee counts");
        Check(WishContentCore.GolfCounts(true, false, false), "on, no tee subject: EA's answer");

        // wishlifetimeload: (slot0WasLifetime, slot0Now)
        Check(WishContentCore.LifetimeDropped(true, false), "lifetime wish in slot 0 before, empty after: dropped");
        Check(!WishContentCore.LifetimeDropped(true, true), "slot 0 filled again (EA's SetupForNewSim): not dropped");
        Check(!WishContentCore.LifetimeDropped(false, false), "no lifetime wish before: nothing to put back");

        // wishgatedweighthh
        Check(WishContentCore.GatedWeight(true, 0f, 0.01f) == 1f, "on, weightless wish with a trait test: weight 1");
        Check(WishContentCore.GatedWeight(false, 0f, 0.01f) == 0.01f, "off: EA's 0.01");
        Check(WishContentCore.GatedWeight(true, 0f, -1f) == -1f, "on, the Sim fails the test: still excluded");
        Check(WishContentCore.GatedWeight(true, 100f, 0.01f) == 0.01f, "on, a weighted wish with a low score: EA's weight");
        Check(WishContentCore.GatedWeight(true, 0f, 1f) == 1f, "on, a plain weightless wish: EA's 1");

        // wishmealsubject
        Check(WishContentCore.MealCounts(true, true, true), "on, the wish's meal: counts");
        Check(!WishContentCore.MealCounts(true, true, false), "on, another meal: refused");
        Check(WishContentCore.MealCounts(false, true, false), "off, another meal: EA completes");
        Check(WishContentCore.MealCounts(true, false, false), "on, a wish with no meal subject: EA's answer");

        Console.WriteLine("wishcontent selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
