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

        // wishnurturinghh
        Check(WishContentCore.TraitEntryAction(true, false, true, false, true, false) == 1, "on: EA's wrong required trait becomes the tree's");
        Check(WishContentCore.TraitEntryAction(true, true, true, false, false, true) == 0, "on: already the tree's trait: left");
        Check(WishContentCore.TraitEntryAction(true, false, false, false, true, false) == 0, "on: an optional entry: left");
        Check(WishContentCore.TraitEntryAction(true, false, true, true, true, false) == 0, "on: an excluded entry: left");
        Check(WishContentCore.TraitEntryAction(false, true, true, false, false, true) == 2, "off after an on: put back");
        Check(WishContentCore.TraitEntryAction(false, false, true, false, false, true) == 0, "off, never changed: left (a pack's own fix stays)");
        Check(WishContentCore.TraitEntryAction(false, true, true, false, true, false) == 0, "off: EA's entry: left");

        // wishtraitroothh
        Check(WishContentCore.TraitFromCheckName("HaveDaredevilTraitCheckFunction") == "Daredevil", "trait from a Have<X>Trait check");
        Check(WishContentCore.TraitFromCheckName("HaveCouchPotatoTraitCheckFunction") == "CouchPotato", "two-word trait");
        Check(WishContentCore.TraitFromCheckName("DefaultCheckFunction") == null, "another check function: none");
        Check(WishContentCore.TraitFromCheckName("HaveTraitCheckFunction") == null, "no trait name: none");
        Check(WishContentCore.TraitFromCheckName(null) == null, "no check function: none");
        Check(WishContentCore.IsTraitRootName("Have Daredevil Trait"), "root name");
        Check(WishContentCore.IsTraitRootName("Have Photographer's Eye Trait (EP1)"), "pack root name");
        Check(!WishContentCore.IsTraitRootName("Have Trait"), "no trait: not a root name");
        Check(!WishContentCore.IsTraitRootName("Have Private Wedding"), "another wish: not a root name");
        Check(!WishContentCore.IsTraitRootName("Have Evil Trait Friend") && !WishContentCore.IsTraitRootName(null), "not a root name");
        Check(WishContentCore.TraitRootAction(false, true) == 0 && WishContentCore.TraitRootAction(false, false) == 0, "off: left as EA");
        Check(WishContentCore.TraitRootAction(true, false) == 1, "on, the Sim lacks the trait: wait for kTraitGained");
        Check(WishContentCore.TraitRootAction(true, true) == 2, "on, the Sim has the trait: complete now");

        // wishmealsubject
        Check(WishContentCore.MealCounts(true, true, true), "on, the wish's meal: counts");
        Check(!WishContentCore.MealCounts(true, true, false), "on, another meal: refused");
        Check(WishContentCore.MealCounts(false, true, false), "off, another meal: EA completes");
        Check(WishContentCore.MealCounts(true, false, false), "on, a wish with no meal subject: EA's answer");

        // wishfullmoonhh
        Check(!WishContentCore.FullMoonThirdParty(false, false, WishContentCore.kFullMoonPrimitive), "off: Is Full Moon keeps EA's owner listener");
        Check(WishContentCore.FullMoonThirdParty(true, false, WishContentCore.kFullMoonPrimitive), "on: Is Full Moon is third-party");
        Check(!WishContentCore.FullMoonThirdParty(true, false, 202586695u), "on, another primitive: EA's flag");
        Check(WishContentCore.FullMoonThirdParty(false, true, 202586695u), "EA's third-party flag kept");

        // wishpetgatehh
        Check(!WishContentCore.PetGateThrowAway(false, true), "off: EA's gate waits");
        Check(WishContentCore.PetGateThrowAway(true, true), "on, no pet: thrown away");
        Check(!WishContentCore.PetGateThrowAway(true, false), "on, EA completes or throws away: EA's answer");
        Check(WishContentCore.PetGateSweep(false, false) == 0 && WishContentCore.PetGateSweep(false, true) == 0, "off: waiting gates left as EA");
        Check(WishContentCore.PetGateSweep(true, false) == 1, "on, still no pet: removed");
        Check(WishContentCore.PetGateSweep(true, true) == 2, "on, the pet is there: completed");

        // wishdateroothh
        Check(!WishContentCore.DateRootWaits(false, true, true, true), "off: EA throws the child's dating root away");
        Check(WishContentCore.DateRootWaits(true, true, true, true), "on: a child's dating root waits");
        Check(!WishContentCore.DateRootWaits(true, true, false, true), "on, not a root (a date wish): EA's answer");
        Check(!WishContentCore.DateRootWaits(true, true, true, false), "on, a teen or older: EA's answer");
        Check(!WishContentCore.DateRootWaits(true, false, true, true), "on, EA does not throw away: EA's answer");

        // wishschoolgatehh
        Check(!WishContentCore.SchoolFirst(false, true, true), "off: EA sets up a new child's wishes before the school");
        Check(WishContentCore.SchoolFirst(true, true, true), "on: a new child with no school gets it first");
        Check(!WishContentCore.SchoolFirst(true, true, false), "on, the child has a school: nothing to do");
        Check(!WishContentCore.SchoolFirst(true, false, true), "on, not a human child: nothing to do");

        // wishpromisedecayhh
        Check(WishContentCore.PromisedParentAd(false, true, 0.5f, 0f, 100f, -1f, -50f) == -50f, "off: EA's decayed value under a promised parent");
        Check(WishContentCore.PromisedParentAd(true, true, 0.5f, 0f, 100f, -1f, -50f) == 50f, "on, promised parent completed late: the full scale");
        Check(WishContentCore.PromisedParentAd(true, true, 0.5f, 10f, 30f, 0.25f, 12.5f) == 20f, "on, promised parent part way: the full scale over the minimum");
        Check(WishContentCore.PromisedParentAd(true, false, 0.5f, 0f, 100f, -1f, -50f) == -50f, "on, parent not promised: EA's decay kept");
        Check(WishContentCore.PromisedParentAd(true, true, -1f, 0f, 100f, -1f, -1f) == -1f, "on, child excluded by EA: stays excluded");
        Check(WishContentCore.PromisedParentAd(true, true, 0.5f, 0f, 100f, 1f, 50f) == 50f, "on, scale already 1: EA's value");

        // wishgeyserrifthh
        Check(WishContentCore.GeyserTriggerAction(false, false, true, false) == 0, "off: EA's kInteractionSuccess left");
        Check(WishContentCore.GeyserTriggerAction(true, false, true, false) == 1, "on: the trigger becomes kExploredGeyserRift");
        Check(WishContentCore.GeyserTriggerAction(true, true, false, true) == 0, "on, already the geyser event: nothing to write");
        Check(WishContentCore.GeyserTriggerAction(false, true, false, true) == 2, "off after an on: back to EA's trigger");
        Check(WishContentCore.GeyserTriggerAction(false, false, false, true) == 0, "off, never written by us: left alone");
        Check(WishContentCore.GeyserTriggerAction(true, false, false, false) == 0, "on, a trigger neither EA's nor ours: left alone");

        // wishlearnskillhh, wishnolisthh: DataAction(on, changedBefore, isEa, isFix)
        Check(WishContentCore.DataAction(true, false, true, false) == 1, "on, EA's value: write the fix");
        Check(WishContentCore.DataAction(true, true, false, true) == 0, "on, already fixed: nothing");
        Check(WishContentCore.DataAction(false, true, false, true) == 2, "off after an on: EA's value back");
        Check(WishContentCore.DataAction(false, false, false, true) == 0, "off, never written by us: left alone");
        Check(WishContentCore.DataAction(false, true, true, false) == 0, "off, EA's value: nothing");
        Check(WishContentCore.DataAction(true, false, false, false) == 0, "on, another mod's value: left alone");

        Console.WriteLine("wishcontent selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
