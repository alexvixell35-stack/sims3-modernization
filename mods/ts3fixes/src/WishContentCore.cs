namespace Ts3Fixes
{
    // Game-independent rules of the wish content fixes (WishContent.cs, docs/923). Offline self-check:
    // tools/selftest/wishcontent (node tools/selftest/wishcontent/run.ts).
    public static class WishContentCore
    {
        // wishlikingempty: DreamNodeInstance's constructor turns an empty careers list and an empty mood-flavor list into null
        // ("any"), but keeps an empty relationship list as it is. RelationshipScore reads null as "any relationship" and a list
        // as "only these", so an empty list scores 0 for everyone. True = read this node's list as null, as EA does for the others.
        public static bool LikingAsAny(bool on, bool hasList, int count)
        {
            return on && hasList && count == 0;
        }

        // wishfortunebranch: the career branch a Fortune Teller level-10 lifetime wish's check tests. EA's two check functions pass
        // each other's branch ("Mystic" for the Scam Artist wish, "ScamArtist" for the Mystic wish); the two feedback functions
        // pass their own.
        public const string kMystic = "Mystic", kScamArtist = "ScamArtist";
        public static string FortuneCheckBranch(bool on, bool scamArtistWish)
        {
            bool scam = on ? scamArtistWish : !scamArtistWish;  // EA: the other wish's branch
            return scam ? kScamArtist : kMystic;
        }

        // wishfightwinner: did the Sim whose copy of the "Fight!" social event this is win? ActorWonFight is about the social's
        // actor; on the recipient's copy (WasRecipient) the actor is the other Sim. EA's own FightHelper reads it this way.
        public static bool OwnerWonFight(bool actorWonFight, bool wasRecipient)
        {
            return actorWonFight ? !wasRecipient : wasRecipient;
        }

        // The "won" test of the two occult fight wishes: EA reads ActorWonFight as is, so on the recipient's copy a loss counts
        // as a win and a win as a loss.
        public static bool FightWon(bool on, bool actorWonFight, bool wasRecipient)
        {
            return on ? OwnerWonFight(actorWonFight, wasRecipient) : actorWonFight;
        }

        // wishcaninelittle: does the Canine Companion check complete? EA's check counts dog friends with AllDogsMask only, its
        // completion (feedback) function with AllDogsMask | AllLittleDogsMask.
        public static bool CanineComplete(bool on, int bigDogFriends, int allDogFriends, int needed)
        {
            return (on ? allDogFriends : bigDogFriends) >= needed;
        }

        // wishfashionadvice: send kGaveFashionAdvice after a finished fashion advice? Only for FinishGiveFashionAdvice itself
        // (FinishGiveBadMakeover overrides the step), with both Sims there.
        public static bool SendFashionAdvice(bool on, bool fashionAdviceItself, bool bothSims)
        {
            return on && fashionAdviceItself && bothSims;
        }

        // wishgolfrange: does a record EA's completion function accepted count? The wish names a tee (its subject, the one its
        // check function tests); EA's completion function ignores it. A wish with no tee subject is left to EA.
        public static bool GolfCounts(bool on, bool wishHasTee, bool sameTee)
        {
            return !on || !wishHasTee || sameTee;
        }

        // wishtraitroothh: the trait of a "Have <X> Trait" root from its check function's name (HaveDaredevilTraitCheckFunction
        // -> Daredevil); null for any other check function.
        public static string TraitFromCheckName(string m)
        {
            const string a = "Have", z = "TraitCheckFunction";
            if (m == null || m.Length <= a.Length + z.Length || !m.StartsWith(a) || !m.EndsWith(z)) return null;
            return m.Substring(a.Length, m.Length - a.Length - z.Length);
        }

        // wishnurturinghh: what a sync does with a wish's one trait entry. 0 leave it, 1 name the tree's trait (switch on, the
        // entry is EA's required wrong trait), 2 put EA's back (switch off, after an on changed it, the entry is the tree's).
        public static int TraitEntryAction(bool on, bool changedBefore, bool required, bool excluded, bool namesWrong, bool namesTree)
        {
            if (!required || excluded) return 0;
            if (on) return namesWrong ? 1 : 0;
            return changedBefore && namesTree ? 2 : 0;
        }

        // wishtraitroothh: a trait tree's root primitive is named "Have <X> Trait", with " (EP<n>)" after it in a pack.
        public static bool IsTraitRootName(string n)
        {
            if (n == null) return false;
            int k = n.LastIndexOf(" (EP");
            if (k > 0 && n.EndsWith(")")) n = n.Substring(0, k);
            return n.Length > "Have  Trait".Length && n.StartsWith("Have ") && n.EndsWith(" Trait");
        }

        // wishtraitroothh: what a sync does with a waiting trait root. 0 leave it (switch off), 1 re-arm it on kTraitGained,
        // 2 complete it now (the Sim already has the trait: EA's setup completes it the same way).
        public static int TraitRootAction(bool on, bool simHasTrait)
        {
            return !on ? 0 : simHasTrait ? 2 : 1;
        }

        // wishmealsubject: does a meal-quality completion count? Only for the wish's own meal when it has one (EA's other meal
        // functions test it with RecipeMatchesSubject); a wish with no meal subject keeps EA's answer.
        public static bool MealCounts(bool on, bool wishHasMeal, bool sameMeal)
        {
            return !on || !wishHasMeal || sameMeal;
        }

        // wishlifetimeload: did OnLoadFixup drop the lifetime wish? Slot 0 held it (a major wish) before and is empty after.
        public static bool LifetimeDropped(bool slot0WasLifetime, bool slot0Now)
        {
            return slot0WasLifetime && !slot0Now;
        }

        // wishfullmoonhh: does the primitive read as satisfiable by a third party? EA's flag, or "Is Full Moon" with the switch on.
        public const uint kFullMoonPrimitive = 203587021u;
        public static bool FullMoonThirdParty(bool on, bool eaThirdParty, uint primitiveId)
        {
            return eaThirdParty || (on && primitiveId == kFullMoonPrimitive);
        }

        // wishpetgatehh: a pet gate ("Have Pet / Dog / Cat / Horse", no trigger) whose check found no such pet is thrown away
        // with the switch on (EA's "Have No <pet>" answer for its own miss), so its repeatable parent tests it again later.
        public static bool PetGateThrowAway(bool on, bool eaWaits)
        {
            return on && eaWaits;
        }

        // wishdateroothh: "Go on 1st date", the root of Dating Progression, answers kThrowAway for a child; EA tests a root only at
        // the Sim's wish setup, so a Sim set up as a child never gets the tree. With the switch on, a child's dating root waits
        // (kBecomeActiveButNonVisible, EA's answer for an age-gated root). Only EA's kThrowAway at the root is changed.
        public static bool DateRootWaits(bool on, bool eaThrows, bool root, bool childOrBelow)
        {
            return on && eaThrows && root && childOrBelow;
        }

        // wishpromisedecayhh: EA scales a new wish by the share of its parent's SatisfactionTime left (lifeTimeWeight) and
        // means to skip that under a promise, but tests the new child, never promised there. A pinned parent completed after
        // that time gives a negative scale and the follow-up is dropped. With the switch on, a promised parent gives the
        // scale 1: weight * (max - min) + min. A child EA excluded (weight < 0) or already at scale 1 keeps EA's value.
        public static float PromisedParentAd(bool on, bool parentPromised, float weight, float min, float max, float scale, float ea)
        {
            if (!on || !parentPromised || weight < 0f || scale == 1f) return ea;
            return weight * (max - min) + min;
        }

        // wishgeyserrifthh: what a sync writes to the "Explore a Geyser Rift" primitive's trigger. 0 nothing, 1 the event its
        // feedback function waits for (kExploredGeyserRift; switch on, the trigger still EA's kInteractionSuccess), 2 back to
        // EA's trigger (switch off, after an on wrote ours). A trigger that is neither (another mod's) is left alone.
        public static int GeyserTriggerAction(bool on, bool patchedBefore, bool isEaTrigger, bool isFixTrigger)
        {
            if (on) return isEaTrigger ? 1 : 0;
            return patchedBefore && isFixTrigger ? 2 : 0;
        }

        // wishlearnskillhh, wishnolisthh: what a sync does with one node's field. 0 leave it, 1 write the fix (switch on, the
        // field still holds EA's value), 2 put EA's value back (switch off, after an on wrote ours). A value that is neither
        // (another mod's) is left alone.
        public static int DataAction(bool on, bool changedBefore, bool isEa, bool isFix)
        {
            if (on) return isEa ? 1 : 0;
            return changedBefore && isFix ? 2 : 0;
        }

        // wishschoolgatehh: at the toddler -> child age-up EA sets up the child's wishes before it assigns the school, and a
        // gift event in between runs the first wish update, so school gates are tested with no school and thrown away. With
        // the switch on, a human child with no school gets it just before the wish setup.
        public static bool SchoolFirst(bool on, bool child, bool noSchool)
        {
            return on && child && noSchool;
        }

        // A gate already waiting at a sync: 0 left as EA, 1 removed (no pet yet), 2 completed (the pet is there now).
        public static int PetGateSweep(bool on, bool petThere)
        {
            return !on ? 0 : petThere ? 2 : 1;
        }
    }
}
// mutant: ["off reads the list as any","return on && hasList && count == 0;","return hasList && count == 0;"]
// mutant: ["loser wins the fight wish","return actorWonFight ? !wasRecipient : wasRecipient;","return actorWonFight;"]
// mutant: ["other mod trait entry overwritten","if (on) return namesWrong ? 1 : 0;","if (on) return 1;"]
// mutant: ["trigger of another mod overwritten","if (on) return isEaTrigger ? 1 : 0;","if (on) return 1;"]
// mutant: ["off does not put the data back","return changedBefore && isFix ? 2 : 0;","return 0;"]
// mutant: ["excluded child wish scaled","|| weight < 0f || scale == 1f) return ea;","|| scale == 1f) return ea;"]
// mutant: ["school first with a school","return on && child && noSchool;","return on && child;"]
// mutant: ["waiting root completed without the trait","return !on ? 0 : simHasTrait ? 2 : 1;","return !on ? 0 : 2;"]
