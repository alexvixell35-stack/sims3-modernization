namespace Ts3Fixes
{
    // Game-independent rules of the wish engine fixes (WishEngine.cs, docs/924). Offline self-check:
    // tools/selftest/wishengine (node tools/selftest/wishengine/run.ts).
    public static class WishEngineCore
    {
        // WishTraitShare: a trait tree's root primitive is named "Have <X> Trait", with " (EP<n>)" after it in a pack.
        // shortcut: the same test as WishContentCore.IsTraitRootName (docs/923 §9, PR #1013); keep one when both are merged.
        public static bool IsTraitRootName(string n)
        {
            if (n == null) return false;
            int k = n.LastIndexOf(" (EP");
            if (k > 0 && n.EndsWith(")")) n = n.Substring(0, k);
            return n.Length > "Have  Trait".Length && n.StartsWith("Have ") && n.EndsWith(" Trait");
        }

        // wishweightscalehh (docs/924 §5.1): ActiveDreamNode.CalculateWeight returns 1 for a node whose six weights are all 0
        // and that has no gate, but for one with a gate (a zero-check flag, a required or excluded trait) the same base 1 goes
        // through the gates and is divided by 100 with the rest: 0.01. A gate should only exclude. With the switch on, a node
        // whose weights are all 0 and that passed its gates gets 1, as the plain path. An exclusion (-1, or 0) and every node
        // with a weight stay EA's.
        public static float Weight(bool on, float weightSum, float eaWeight)
        {
            return on && weightSum == 0f && eaWeight > 0f ? 1f : eaWeight;
        }

        // wishtraitgatehh (docs/924 §5.4): DreamNodeInstance.TraitsScore counts only plain trait entries (a required trait the
        // Sim has is not a match), so a node whose list holds only required or excluded entries and whose MinTraitsMatch is
        // above 0 scores 0 for every Sim who passes them: with TraitsZeroCheck the wish is never offered, and its
        // TraitsWeight is never earned. With the switch on, such a node scores 1 for a Sim who passes its gates; EA's -1
        // (a gate failed) and every node with a plain entry stay EA's.
        public static bool GateOnlyZero(float eaScore, int plain, int gates, int minMatch)
        {
            return eaScore == 0f && plain == 0 && gates > 0 && minMatch > 0;
        }

        public static float TraitScore(bool on, float eaScore, int plain, int gates, int minMatch)
        {
            return on && GateOnlyZero(eaScore, plain, gates, minMatch) ? 1f : eaScore;
        }

        // wishskillfloorhh (docs/924 §5.12): DreamNodeInstance.SkillScoreHelper scores a listed skill only at level 1 or more
        // (GetSkillLevel is -1 for an unlearned skill), then Interpolate(level, MaxSkills, MinSkills). A backwards range
        // (MinSkills above MaxSkills: the lower the level, the higher the score; 440 visible wishes) so never scores its own
        // top, a skill at level 0 or not learned, which EA's own IsPlayerVisible treats alike. "N..0" (19 wishes) names level 0
        // as the best. With the switch on, such a level scores as level 0. A forward range and 0..0 ("has the skill") stay EA's.
        // With the skill zero check, only a range whose best end is level 0 ("N..0") is the case: a zero-check ladder that
        // names level 1 or more as its best ("Improve at $skill 2..1": at most level 1) gates on having the skill, as 0..0
        // does, so an unlearned skill stays out (2026-12-11: scoring it opened "Improve at X" for every unlearned skill).
        public static bool SkillFloorCase(int level, int minSkill, int maxSkill, bool zeroCheck)
        {
            return level <= 0 && minSkill > maxSkill && (!zeroCheck || maxSkill <= 0);
        }

        public static float SkillFloor(bool on, float eaMax, int level, int minSkill, int maxSkill, bool zeroCheck)
        {
            if (!on || !SkillFloorCase(level, minSkill, maxSkill, zeroCheck)) return eaMax;
            float v = (0f - minSkill) / (maxSkill - minSkill);  // EA's Interpolate(0, max, min), clamped as EA does
            v = v < 0f ? 0f : (v > 1f ? 1f : v);
            return v > eaMax ? v : eaMax;
        }

        // wishlifetimehh (docs/924 §5.10): ActiveDreamNode.CalculateAdvertisement scales a child's chance by how much of the
        // parent's time is left. EA picks the timer by the CHILD's Repeatable flag but reads the parent's timers, and a
        // repeatable parent never resets its active time (Reset clears only the repeat timer), so a one-off child of a
        // repeatable parent with a SatisfactionTime loses its chance as the parent ages, past 0 to below the minimum.
        // LifeFactor is EA's formula for a given flag; FixedLifeFactor uses the parent's flag and keeps the result in 0..1.
        // wishtraitexcludehh (docs/924 §5.7): a trait EA excludes from a wish in at least half of the wish's nodes, and requires
        // in none, is taken as EA's rule for that wish (the nodes that leave it open are the oversight).
        // wishstalebranchhh (docs/924 §5.8-5.9): a branch's gates. StateGate: GateOwner for a check EA's code makes return
        // kAutoSatisfy exactly while a state of the wish's owner holds, GateSubject for one that reads the wish's subject the
        // same way, GateNone otherwise [verified, decompiled 12-08: every check function on a hidden ancestor of a wish with a
        // repeating hub below, docs/data/wish-gate-census.csv]. Traits: TraitChecks, every check whose returns are all
        // HaveTraitHelperFunction (89; not told by trigger event: four have none in the data). Left out on purpose: checks that hold at one moment and
        // not after (celebrity level n exactly, a first kiss, one conversation's flirty context), partner (EA counts an
        // engaged or married Sim as not a partner) and states that never end (Is Born, skill levels, visits).
        public const int GateNone = 0, GateOwner = 1, GateSubject = 2;
        static readonly string[] TraitChecks = {
            "HaveAdventurousPetTrait", "HaveAdventurousTraitCheckFunction", "HaveAggressivePetTrait",
            "HaveAgilePetTrait", "HaveAnglerTrait", "HaveAnimalLoverTraitCheckFunction", "HaveArtisticTrait",
            "HaveAthleticTrait", "HaveAvantGardeTrait", "HaveBookwormTrait", "HaveBornSalesmanTrait",
            "HaveBravePetTrait", "HaveCantStandArtTrait", "HaveCatPersonTraitCheckFunction", "HaveCharismaticTrait",
            "HaveCluelessPetTrait", "HaveComputerWizTrait", "HaveCouchPotatoTrait", "HaveCowardTrait",
            "HaveDaredevilTraitCheckFunction", "HaveDestructivePetTrait", "HaveDisciplinedTraitCheckFunction",
            "HaveDivaTraitCheckFunction", "HaveDogPersonTraitCheckFunction", "HaveEccentricTrait",
            "HaveEnironmentallyConsciousTrait", "HaveEquestrianTraitCheckFunction", "HaveEvilTraitCheckFunction",
            "HaveFastPetTrait", "HaveFriendlyPetTrait", "HaveFriendlyTraitCheckFunction", "HaveFrugalTrait",
            "HaveGathererTrait", "HaveGeniusPetTrait", "HaveGeniusTrait", "HaveGentlePetTrait", "HaveGoodTrait",
            "HaveGreenThumbTrait", "HaveHandyTraitCheckFunction", "HaveHatesJumpingPetTrait",
            "HaveHatesTheOutdoorsTrait", "HaveHopelessRomanticTrait", "HaveHunterPetTrait", "HaveHydrophobicPetTrait",
            "HaveHyperPetTrait", "HaveIndependentPetTrait", "HaveInsaneTraitCheckFunction",
            "HaveKleptomaniacTraitCheckFunction", "HaveLazyPetTrait", "HaveLikesSwimmingPetTrait", "HaveLonerTrait",
            "HaveLoserTrait", "HaveLovesTheOutdoorsTrait", "HaveLovesToSwimTrait", "HaveLoyalPetTrait",
            "HaveMeanPetTrait", "HaveMeanTrait", "HaveMoochTrait", "HaveNaturalBornPerformerTraitCheckFunction",
            "HaveNaturalCookTrait", "HaveNeatPetTrait", "HaveNeatTraitCheckFunction", "HaveNervousPetTrait",
            "HaveNeuroticTraitCheckFunction", "HaveNoisyPetTrait", "HaveNonDestructivePetTrait", "HaveNurturingTrait",
            "HavePartyAnimalTraitCheckFunction", "HavePerceptiveTrait", "HavePerfectionistTrait",
            "HavePhotographersEyeCheckFunction", "HavePiggyPetTrait", "HavePlayfulPetTrait", "HaveProperTrait",
            "HaveProudPetTrait", "HaveQuietPetTrait", "HaveRebelliousTraitCheckFunction", "HaveSailorTrait",
            "HaveSavvySculptorTrait", "HaveShyPetTrait", "HaveShyTrait", "HaveSkittishPetTrait",
            "HaveSnobTraitCheckFunction", "HaveSocialButterflyTraitCheckFunction", "HaveUntrainedHorseTrait",
            "HaveVegetarianTrait", "HaveVirtuosoTrait", "HaveWorkaholicTraitCheckFunction", "HaveXFactorTrait"
        };
        public static int StateGate(string checkFunction)
        {
            if (checkFunction == null) return GateNone;
            if (System.Array.IndexOf(TraitChecks, checkFunction) >= 0) return GateOwner;
            switch (checkFunction)
            {
                case "IsSummerCheckFunction": case "IsFallCheckFunction": case "IsWinterCheckFunction": case "IsSpringCheckFunction":
                case "IsSummerHolidayCheckFunction": case "IsFallHolidayCheckFunction": case "IsWinterHolidayCheckFunction":
                case "IsSpringHolidayCheckFunction":
                case "BecomeAChildCheckFunction": case "BecomeATeenCheckFunction": case "BeAnEdlerCheckFunction":
                case "IsTeenOrOlderCheckFunction": case "IsYoungAdultOrOlderCheckFunction":
                case "HaveNoJobCheckFunction": case "HaveBossCheckFunction": case "HavingMidlifeCrisisCheckFunction":
                case "EnrollInUniversityCheckFunction": case "HaveAHorseCheckFunction": case "ImAMummyCheckFunction":
                case "HasImaginaryDollFunction": case "HaveNFriendsOrBetterCheckFunction": case "CurrentlyInABandCheckFunction":
                case "IAmAtAPartyCheckFunction": case "InvitedToPartyCheckFunction":
                case "IsUniversityWorldCheckFunction":
                    return GateOwner;
                case "SimIsABabyCheckFunction": case "SimIsAToddlerCheckFunction": case "SimIsAChildCheckFunction":
                case "SimIsATeenCheckFunction": case "SimLivesInMyHouseholdRightNowCheckFunction": case "BeMarriedCheckFunction":
                case "BeFriendsWithSimCheckFunction": case "BeBestFriendsWithSimCheckFunction": case "BeEnemyWithSimCheckFunction":
                case "HaveNegativeRelationshipWithSimCheckFunction": case "IsOccultCheckFunction":
                case "HaveACategoryCheckFunction": case "HaveNoCategoryCheckFunction":
                    return GateSubject;
                default:
                    return GateNone;
            }
        }

        // Can a one-time event (a hidden node's TriggerEvent, EA's EventTypeId name) end the state a gate checks? Then the
        // wishes below the event react to that end and the gate is skipped (docs/924 §5.9): a mean social or a lost
        // friendship below a relationship gate (Lost Friendship), the party ending or the arrival below a party gate, being
        // fired below "have a boss", the birthday below "becoming a child / teen / elder". No event ends a season, a holiday,
        // a trait, an age or a household.
        public static bool EventEndsGate(string checkFunction, string triggerEvent)
        {
            if (checkFunction == null || triggerEvent == null) return false;
            switch (checkFunction)
            {
                case "BeFriendsWithSimCheckFunction": case "BeBestFriendsWithSimCheckFunction": case "BeMarriedCheckFunction":
                case "BeEnemyWithSimCheckFunction": case "HaveNegativeRelationshipWithSimCheckFunction":
                    return triggerEvent == "kSocialInteraction" || triggerEvent == "kRecievedMeanSocial" || triggerEvent == "kRelationshipLTRChanged";
                case "IAmAtAPartyCheckFunction": case "InvitedToPartyCheckFunction":
                    return triggerEvent == "kPartyOver" || triggerEvent == "kPartyArrivedGuest";
                case "HaveBossCheckFunction":
                    return triggerEvent == "kLeftJob";
                case "BecomeAChildCheckFunction": case "BecomeATeenCheckFunction": case "BeAnEdlerCheckFunction":
                    return triggerEvent == "kThrewParty" || triggerEvent == "kSimAgeTransition";
                default:
                    return false;
            }
        }

        // The season gates with no state check: SeasonOfPrimitive gives the season-start wish primitives (EA ids; season bits
        // as Sims3.SimIFace.Enums.Season: Summer 1, Fall 2, Winter 4, Spring 8): <Season> Begins (also a state check),
        // <Season> Holiday Announced, First Snow Day, <Season> Festival Begins, Visit <Season> Festival. 0: none.
        public static int SeasonOfPrimitive(uint id)
        {
            switch (id)
            {
                case 202590141u: case 202590091u: case 202590021u: case 202590025u: return 1;  // summer
                case 202590142u: case 202590094u: case 202590022u: case 202590026u: return 2;  // fall
                case 202590143u: case 202590092u: case 202590111u: case 202590023u: case 202590027u: return 4;  // winter
                case 202590144u: case 202590093u: case 202590024u: case 202590028u: return 8;  // spring
                default: return 0;
            }
        }

        public static bool OutOfSeason(int wishSeason, int current)
        {
            return wishSeason != 0 && current != 0 && (wishSeason & current) == 0;
        }

        public static bool MajorityExcluded(int excluded, int nodes, bool requiredSomewhere)
        {
            return !requiredSomewhere && nodes >= 2 && excluded < nodes && excluded * 2 >= nodes;
        }

        public static float LifeFactor(bool repeats, float repeatTime, float repeatTimer, float satTime, float timeActive, bool promised)
        {
            float limit = repeats ? repeatTime : satTime, t = repeats ? repeatTimer : timeActive;
            if (limit == 0f || promised) return 1f;
            return (limit - t) / limit;
        }

        public static float FixedLifeFactor(bool parentRepeats, float repeatTime, float repeatTimer, float satTime, float timeActive, bool promised)
        {
            return System.Math.Max(0f, System.Math.Min(1f, LifeFactor(parentRepeats, repeatTime, repeatTimer, satTime, timeActive, promised)));
        }

        // The case the switch changes: zero weights, passed the gates, EA's gated answer (below the plain path's 1).
        public static bool GatedZeroWeight(float weightSum, float eaWeight)
        {
            return weightSum == 0f && eaWeight > 0f && eaWeight < 1f;
        }

        // wishretirehh (docs/924 M2): what happens to a wish that left the offered list (mDreamNodes) during one manager
        // Update. NotLeft: still offered, promised, completed, no longer active, or hidden (not a wish). KeepChain: an
        // unseen completion would still roll children (non-promise-link ones), a chain EA meant. KeepRepeat: EA puts a
        // repeatable wish to sleep and brings it back. Retire: nothing would follow it; its listener goes, and the node stays
        // a sim-day, still blocking its own tree from offering it again (IsNodeAlreadyActive: node and subject).
        public const int NotLeft = 0, KeepChain = 1, KeepRepeat = 2, Retire = 3;

        public static int LeftPanel(bool visible, bool stillOffered, bool stillActive, bool complete, bool promised,
            int nonPromiseChildren, bool repeatable)
        {
            if (!visible || stillOffered || !stillActive || complete || promised) return NotLeft;
            if (nonPromiseChildren > 0) return KeepChain;
            if (repeatable) return KeepRepeat;
            return Retire;
        }
    }
}
