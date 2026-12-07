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

        // wishgatedweighthh: the weight of a wish with all six weights 0. EA gives it 1, but returns 1/100 (the scale of a weighted
        // sum) when the wish has a required or excluded trait or a zero check; a failed test (-1) and weighted wishes stay EA's.
        public static float GatedWeight(bool on, float weightSum, float ea)
        {
            return on && weightSum == 0f && ea > 0f ? 1f : ea;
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
    }
}
