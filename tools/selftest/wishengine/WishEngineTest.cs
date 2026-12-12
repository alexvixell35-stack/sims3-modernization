using System;
using Ts3Fixes;

// Offline checks of WishEngineCore (wish engine fixes, docs/924): what each switch changes against EA's answer.
static class WishEngineTest
{
    static int sFail, sRun;

    static void Check(bool ok, string what)
    {
        sRun++;
        if (!ok) { sFail++; Console.WriteLine("FAIL " + what); }
    }

    static int Main()
    {
        // wishweightscalehh: EA's CalculateWeight answers 1 (no weights, no gate), 0.01 (no weights, gate passed),
        // -1 (excluded by a gate), or sum(weight x score) / 100 (any weight)
        Check(WishEngineCore.Weight(true, 0f, 0.01f) == 1f, "on, no weights, gate passed: 1 as the plain path");
        Check(WishEngineCore.Weight(false, 0f, 0.01f) == 0.01f, "off: EA's 0.01");
        Check(WishEngineCore.Weight(true, 0f, 1f) == 1f, "on, no weights, no gate: EA's 1 stays");
        Check(WishEngineCore.Weight(true, 0f, -1f) == -1f, "on, excluded by a gate: stays excluded");
        Check(WishEngineCore.Weight(true, 50f, 0.3f) == 0.3f, "on, a node with weights: EA's weight");
        Check(WishEngineCore.Weight(true, 50f, 0.01f) == 0.01f, "on, weights with a low score: EA's weight");
        Check(WishEngineCore.GatedZeroWeight(0f, 0.01f), "the gated case is the one changed");
        Check(!WishEngineCore.GatedZeroWeight(0f, 1f), "the plain path is not counted");
        Check(!WishEngineCore.GatedZeroWeight(0f, -1f), "an exclusion is not counted");
        Check(!WishEngineCore.GatedZeroWeight(20f, 0.01f), "a node with weights is not counted");

        // wishtraitgatehh: GateOnlyZero(eaScore, plain, gates, minMatch), TraitScore(on, ...)
        Check(WishEngineCore.TraitScore(true, 0f, 0, 1, 1) == 1f, "on, only a required trait the Sim has: 1");
        Check(WishEngineCore.TraitScore(false, 0f, 0, 1, 1) == 0f, "off: EA's 0");
        Check(WishEngineCore.TraitScore(true, 0f, 0, 3, 1) == 1f, "on, only exclusions the Sim passes: 1");
        Check(WishEngineCore.TraitScore(true, -1f, 0, 1, 1) == -1f, "on, a gate failed: stays excluded");
        Check(WishEngineCore.TraitScore(true, 0f, 2, 1, 1) == 0f, "on, plain entries with no match: EA's 0");
        Check(WishEngineCore.TraitScore(true, 0f, 0, 1, 0) == 0f, "MinTraitsMatch 0 never scores 0 in EA; not this case");
        Check(WishEngineCore.TraitScore(true, 0f, 0, 0, 1) == 0f, "no traits at all: not this case");
        Check(!WishEngineCore.GateOnlyZero(0.5f, 0, 1, 1), "a non-zero score is not counted");

        // wishskillfloorhh: SkillFloorCase(level, min, max, zeroCheck), SkillFloor(on, eaMax, level, min, max, zeroCheck)
        Check(WishEngineCore.SkillFloor(true, 0f, -1, 3, 0, false) == 1f, "on, 3..0, skill not learned: level 0's score, 1");
        Check(WishEngineCore.SkillFloor(true, 0f, -1, 3, 0, true) == 1f, "on, 3..0 with the zero check: the data names level 0, 1");
        Check(WishEngineCore.SkillFloor(true, 0f, 0, 5, 3, false) == 1f, "on, 5..3 weight only (Order pizza), level 0: 1");
        Check(WishEngineCore.SkillFloor(true, 0f, 0, 2, 1, true) == 0f, "on, 2..1 zero-check ladder, level 0: EA's 0 (has the skill)");
        Check(!WishEngineCore.SkillFloorCase(-1, 7, 6, true), "a zero-check ladder with best end 6 is not the case");
        Check(WishEngineCore.SkillFloor(false, 0f, -1, 3, 0, false) == 0f, "off: EA's 0");
        Check(WishEngineCore.SkillFloor(true, 0f, -1, 0, 5, false) == 0f, "on, a forward range: EA's");
        Check(WishEngineCore.SkillFloor(true, 0f, -1, 0, 0, true) == 0f, "on, 0..0 (has the skill): EA's");
        Check(WishEngineCore.SkillFloor(true, 0.5f, 2, 3, 0, false) == 0.5f, "on, a learned level: EA's");
        Check(WishEngineCore.SkillFloor(true, 0.7f, -1, 3, 0, false) == 1f, "on, keeps the larger of the running maximum and 1");
        Check(!WishEngineCore.SkillFloorCase(1, 3, 0, false), "level 1 is EA's own case");

        // wishstalebranchhh: StateGate(checkFunction), EA's names
        const int O = WishEngineCore.GateOwner, S = WishEngineCore.GateSubject, N = WishEngineCore.GateNone;
        Check(WishEngineCore.StateGate("HaveSnobTraitCheckFunction") == O, "a trait check");
        Check(WishEngineCore.StateGate("HaveBookwormTrait") == O, "a trait check without the suffix");
        Check(WishEngineCore.StateGate("HaveDaredevilTraitCheckFunction") == O, "a trait check with no trigger event in the data");
        Check(WishEngineCore.StateGate("SeeSimBecomeEvilCheckFunction") == N, "another Sim gaining a trait is an event");
        Check(WishEngineCore.StateGate("IsWinterCheckFunction") == O, "a season start");
        Check(WishEngineCore.StateGate("IsWinterHolidayCheckFunction") == O, "a holiday");
        Check(WishEngineCore.StateGate("BecomeAChildCheckFunction") == O, "a life stage");
        Check(WishEngineCore.StateGate("BecomeAnElderCheckFunction") == N, "becoming an elder waits for the event");
        Check(WishEngineCore.StateGate("HaveNoJobCheckFunction") == O, "no job");
        // the event rule: a one-time event skips a gate only when it can end the gate's state
        Check(WishEngineCore.EventEndsGate("BeFriendsWithSimCheckFunction", "kRecievedMeanSocial"), "Lost Friendship: a mean social can end a friendship");
        Check(WishEngineCore.EventEndsGate("BeFriendsWithSimCheckFunction", "kRelationshipLTRChanged"), "stop being friends");
        Check(WishEngineCore.EventEndsGate("IAmAtAPartyCheckFunction", "kPartyOver"), "the party ends");
        Check(WishEngineCore.EventEndsGate("BeAnEdlerCheckFunction", "kSimAgeTransition"), "EA's own spelling of the elder check");
        Check(!WishEngineCore.EventEndsGate("IsWinterCheckFunction", "kSimWokeUp"), "waking up ends no season");
        Check(!WishEngineCore.EventEndsGate("IsWinterHolidayCheckFunction", "kSimWokeUp"), "nor a holiday");
        Check(!WishEngineCore.EventEndsGate("HaveNoisyPetTrait", "kBoughtObject"), "a purchase ends no trait");
        Check(!WishEngineCore.EventEndsGate("HaveNFriendsOrBetterCheckFunction", "kSocialInteraction"), "socializing keeps the friend count");
        Check(!WishEngineCore.EventEndsGate("IsOccultCheckFunction", "kSkillLevelUp"), "a skill level ends no occult");
        Check(!WishEngineCore.EventEndsGate(null, "kPartyOver") && !WishEngineCore.EventEndsGate("IAmAtAPartyCheckFunction", null), "nulls");
        Check(WishEngineCore.StateGate("HaveAJobCheckFunction") == N, "Quit job is an event");
        Check(WishEngineCore.StateGate("SimIsAChildCheckFunction") == S, "the subject's age");
        Check(WishEngineCore.StateGate("BeMarriedCheckFunction") == S, "married to the subject");
        Check(WishEngineCore.StateGate("IsOccultCheckFunction") == S, "an occult type");
        Check(WishEngineCore.StateGate("BePartnerWithSimCheckFunction") == N, "partner: engaged counts as not a partner");
        Check(WishEngineCore.StateGate("ReachLevelNCelebrityLevelCheckFunction") == N, "celebrity level n exactly: passing it is not losing it");
        Check(WishEngineCore.StateGate("KissSimForTheFirstTimeCheckFunction") == N, "a first kiss");
        Check(WishEngineCore.StateGate("BeInFlirtyContextCheckFunction") == N, "one conversation's context");
        Check(WishEngineCore.StateGate("IsBornCheckFunction") == N, "never ends");
        Check(WishEngineCore.StateGate("IsUniversityWorldCheckFunction") == O, "the university world");
        Check(WishEngineCore.StateGate(null) == N, "no check function");

        // wishstalebranchhh season gates: SeasonOfPrimitive(id), OutOfSeason(wishSeason, current)
        Check(WishEngineCore.SeasonOfPrimitive(202590143u) == 4, "Winter Begins is winter");
        Check(WishEngineCore.SeasonOfPrimitive(202590111u) == 4, "First Snow Day is winter");
        Check(WishEngineCore.SeasonOfPrimitive(202590093u) == 8, "Spring Holiday Announced is spring");
        Check(WishEngineCore.SeasonOfPrimitive(202590029u) == 0, "Build a Snowman is not a season start");
        Check(WishEngineCore.OutOfSeason(4, 8), "a winter wish in spring");
        Check(!WishEngineCore.OutOfSeason(4, 4), "a winter wish in winter");
        Check(!WishEngineCore.OutOfSeason(0, 8), "no season branch");
        Check(!WishEngineCore.OutOfSeason(4, 0), "no seasons (EP not installed)");

        // wishtraitexcludehh: MajorityExcluded(excluded, nodes, requiredSomewhere)
        Check(WishEngineCore.MajorityExcluded(13, 18, false), "Get Married: Commitment Issues excluded in 13 of 18");
        Check(WishEngineCore.MajorityExcluded(1, 2, false), "half counts");
        Check(!WishEngineCore.MajorityExcluded(1, 3, false), "a minority does not");
        Check(!WishEngineCore.MajorityExcluded(5, 6, true), "required in another node: context, not an oversight");
        Check(!WishEngineCore.MajorityExcluded(3, 3, false), "excluded everywhere: nothing left open");
        Check(!WishEngineCore.MajorityExcluded(1, 1, false), "one node: no majority to read");

        // wishlifetimehh: LifeFactor(repeats, repeatTime, repeatTimer, satTime, timeActive, promised), FixedLifeFactor(parentRepeats, ...)
        Check(WishEngineCore.LifeFactor(false, 0f, 2f, 6f, 12f, false) == -1f, "EA: a one-off child of a 12 h old repeatable parent (6 h) goes to -1");
        Check(WishEngineCore.FixedLifeFactor(true, 0f, 2f, 6f, 12f, false) == 1f, "parent's flag: no repeat timeout, factor 1");
        Check(WishEngineCore.FixedLifeFactor(false, 0f, 0f, 6f, 12f, false) == 0f, "a one-off parent past its time: clamped to 0");
        Check(WishEngineCore.FixedLifeFactor(false, 0f, 0f, 6f, 3f, false) == 0.5f, "half the parent's time left: 0.5, as EA");
        Check(WishEngineCore.FixedLifeFactor(true, 24f, 6f, 0f, 100f, false) == 0.75f, "repeatable parent: its repeat timer, as EA's repeat branch");
        Check(WishEngineCore.FixedLifeFactor(false, 0f, 0f, 6f, 12f, true) == 1f, "promised: 1, as EA");

        // wishretirehh: LeftPanel(visible, stillOffered, stillActive, complete, promised, nonPromiseChildren, repeatable)
        Check(WishEngineCore.LeftPanel(true, false, true, false, false, 0, false) == WishEngineCore.Retire, "left unpromised, childless, not repeatable: retire");
        Check(WishEngineCore.LeftPanel(true, false, true, false, false, 2, false) == WishEngineCore.KeepChain, "children an unseen completion would roll: kept");
        Check(WishEngineCore.LeftPanel(true, false, true, false, false, 0, true) == WishEngineCore.KeepRepeat, "repeatable: kept for EA's return");
        Check(WishEngineCore.LeftPanel(true, false, true, false, true, 0, false) == WishEngineCore.NotLeft, "promised: not touched");
        Check(WishEngineCore.LeftPanel(true, false, true, true, false, 0, false) == WishEngineCore.NotLeft, "completed: EA removes it");
        Check(WishEngineCore.LeftPanel(true, false, false, false, false, 0, false) == WishEngineCore.NotLeft, "no longer active: nothing to do");
        Check(WishEngineCore.LeftPanel(true, true, true, false, false, 0, false) == WishEngineCore.NotLeft, "still offered: not touched");
        Check(WishEngineCore.LeftPanel(false, false, true, false, false, 0, false) == WishEngineCore.NotLeft, "hidden node: not a wish");

        // WishTraitShare
        Check(WishEngineCore.IsTraitRootName("Have Nurturing Trait") && WishEngineCore.IsTraitRootName("Have Disciplined Trait (EP1)"), "trait root names");
        Check(!WishEngineCore.IsTraitRootName("Have Trait") && !WishEngineCore.IsTraitRootName("Have no job") && !WishEngineCore.IsTraitRootName(null), "not trait roots");

        WishDispatchTest.Run(Check);  // wishdispatchshadow (docs/924 §5.13)
        WishDispatchLiveTest.Run(Check);  // wishdispatchhh (docs/924 §5.16)
        WishUpdateTaskTest.Run(Check);  // wishupdatetaskhh (docs/924 §5.17)
        WishM7CensusTest.Run(Check);  // M7 census (docs/924 §5, log only)
        WishSharedShadowTest.Run(Check);  // M7.2 shadow (docs/924 M7, log only)

        Console.WriteLine("wishengine selftest: " + (sRun - sFail) + "/" + sRun + " passed");
        return sFail == 0 ? 0 : 1;
    }
}
