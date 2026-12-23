using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.DynamicChallenges;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.ThoughtBalloons;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Friends over the months (docs/12000). Eight switches, all ON by default. No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   lostfriendreal    [107000-107002] a neglected friend is mourned when the friendship is really over, not for no time at 40
    //   oldfriendbest     [107003-107005] a friend of two weeks and more can still become a best friend
    //   bestfriendwish    [107006-107008] wishes and challenges for a good or best friend also take the higher states
    //   oldfriendtopic    [107009-107011] "Reminisce about old friends" also knows best friends of two weeks and more
    //   coparentkeep      [107012-107014] mother and father of the same child do not forget each other
    //   inlawkeep         [107015-107017] in-laws and step-relatives stay in the panel
    //   oldflirtgone      [107018-107020] a flirt that has faded to nothing is over, a joke years later is only a joke
    //   genieloveend      [107021-107023] the wish for love keeps a relationship from fading only while it is a romance
    //
    // Two passes fade relationships at midnight: EA's Relationship.DecayAll and our copy of its step (EaSpread.cs DecayPair,
    // easpreaddecay). Both work through the hooks here; sFfdDecay says that one of them is at work.
    public static partial class Fixes
    {
        const int kFfdLost = 107000, kFfdBest = 107003, kFfdWish = 107006, kFfdTopic = 107009, kFfdParent = 107012, kFfdInLaw = 107015, kFfdFlirt = 107018, kFfdGenie = 107021;
        const BindingFlags kFfdAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). FfdDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool FfdTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void FfdDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool FfdHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sFfdGenieF = typeof(Relationship).GetField("mIsGenieWishRelationship", kFfdAll), sFfdState = typeof(LongTermRelationship).GetField("mCurrentLtr", kFfdAll);
        static readonly Type sFfdTopicDef = typeof(Sim.ReminiseAbout).GetNestedType("Definition", kFfdAll);
        static readonly FieldInfo sFfdTopicF = sFfdTopicDef == null ? null : sFfdTopicDef.GetField("Rambling", kFfdAll);
        static bool sFfdDecay;  // the midnight fade is at work (no pause inside: one pair, or EA's whole pass)

        // From Apply, not ApplyTuned: at app startup EA builds its delegates for the wishes, and Patch refuses a method that is
        // compiled by then (seen in game). The hook is always in and reads its switch per call.
        static void ApplyFriendFadeWish()
        {
            Type dream = typeof(Sims3.Gameplay.Objects.DreamsAndPromises.DreamsAndPromisesDelegateFunctions), chal = typeof(Sims3.Gameplay.Objects.ChallengeDelegates.ChallengeDelegateFunctions);
            Patch(dream, "BeGoodFriendsWithSimFeedbackFunction", new Type[] { typeof(Event), typeof(ActiveDreamNode) }, typeof(FfdDreamGoodHook), "GoodHook", "GoodOrig");
            Patch(dream, "InviteBestFriendToWeddingPartyFeedbackFunction", new Type[] { typeof(Event), typeof(ActiveDreamNode) }, typeof(FfdDreamInviteHook), "InviteHook", "InviteOrig");
            Patch(chal, "BeGoodFriendsWithSimFeedbackFunction", new Type[] { typeof(Event), typeof(ChallengeNode), typeof(Sim) }, typeof(FfdChalGoodHook), "GoodHook", "GoodOrig");
            Patch(chal, "InviteBestFriendToWeddingPartyFeedbackFunction", new Type[] { typeof(Event), typeof(ChallengeNode), typeof(Sim) }, typeof(FfdChalInviteHook), "InviteHook", "InviteOrig");
        }

        static void ApplyFriendFade()
        {
            if (ShortcutOn("lostfriendreal") || ShortcutOn("oldfriendbest"))  // for lostfriendreal, oldfriendbest
                Patch(typeof(LongTermRelationship), "CalculateLTRState", null, typeof(FfdStateHook), "StateHook", "StateOrig");
            if (ShortcutOn("lostfriendreal") || (ShortcutOn("oldflirtgone") || ShortcutOn("genieloveend")) && FfdHave("genieloveend", sFfdGenieF, "Relationship.mIsGenieWishRelationship"))  // for genieloveend
                Patch(typeof(Relationship), "DecayAll", Type.EmptyTypes, typeof(FfdPassHook), "PassHook", "PassOrig");
            if (ShortcutOn("coparentkeep") || ShortcutOn("inlawkeep") || ShortcutOn("oldflirtgone"))  // for coparentkeep, inlawkeep, oldflirtgone
                Patch(typeof(Relationship), "CanRelationshipDecayAway", Type.EmptyTypes, typeof(FfdAwayHook), "AwayHook", "AwayOrig");
            if (ShortcutOn("oldfriendtopic") && FfdHave("oldfriendtopic", sFfdTopicF, "Sim.ReminiseAbout.Definition.Rambling") && FfdHave("oldfriendtopic", sFfdState, "LongTermRelationship.mCurrentLtr"))
            {
                Patch(sFfdTopicDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(FfdTopicTestHook), "TestHook", "TestOrig");
                Patch(typeof(Sim.ReminiseAbout), "CreateSpeechBalloon", new Type[] { typeof(string), typeof(Sim), typeof(Sim), typeof(ActiveTopic) }, typeof(FfdTopicBalloonHook), "BalloonHook", "BalloonOrig");
            }
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // Does the fade take a friend below "Friend"? Then the pair is distant from this step on, not one step later.
        internal static bool FfdTurnsDistant(bool fading, bool friendly, bool distant, bool pet, float liking, float friend) { return fading && friendly && !distant && !pet && liking < friend; }

        // Does "Old Friend" hide "Best Friend"? best: EA's liking for Best Friend.
        internal static bool FfdHidesBest(LongTermRelationshipTypes state, float liking, float best) { return state == LongTermRelationshipTypes.OldFriend && liking >= best; }

        // Is a flirt over? couple: any bit of a couple. zero: the liking came to 0 in this very step.
        internal static bool FfdFlirtOver(LongTermRelationship.InteractionBits bits, LongTermRelationshipTypes state, bool zero)
        {
            const LongTermRelationship.InteractionBits couple = LongTermRelationship.InteractionBits.Marry | LongTermRelationship.InteractionBits.Propose | LongTermRelationship.InteractionBits.MakeCommitment;
            return zero && (bits & LongTermRelationship.InteractionBits.Romantic) != 0 && (bits & couple) == 0 && (state == LongTermRelationshipTypes.Acquaintance || state == LongTermRelationshipTypes.Stranger);
        }

        // ---- lostfriendreal, oldfriendbest -------------------------------------------------------------------------------

        public class FfdStateHook
        {
            public static LongTermRelationshipTypes StateHook(LongTermRelationship.InteractionBits bits, float liking, LongTermRelationshipTypes now, DateAndTime since, Genealogy a, Genealogy b)
            {
                try
                {
                    // EA fades the liking first and sets the bit "distant friends" after it. In between the pair is "Acquaintance":
                    // that change gives "Lost a Friend" and the next one takes it away, and the friendship is marked as lost for good.
                    if (sFfdDecay && FfdTurnsDistant(true, LTRData.Get(now).IsFriendly, (bits & LongTermRelationship.InteractionBits.DistantFriends) != 0,
                        !a.IMiniSimDescription.IsHuman || !b.IMiniSimDescription.IsHuman, liking, LTRData.Get(LongTermRelationshipTypes.Friend).Liking) && FfdTry("lostfriendreal", kFfdLost))
                    {
                        bits |= LongTermRelationship.InteractionBits.DistantFriends;
                        PatchCounters()[kFfdLost + 1]++;
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfdLost + 2]++; }
                LongTermRelationshipTypes s = StateOrig(bits, liking, now, since, a, b);
                try
                {
                    if (s != LongTermRelationshipTypes.OldFriend || !FfdHidesBest(s, liking, LTRData.Get(LongTermRelationshipTypes.BestFriend).Liking) || !FfdTry("oldfriendbest", kFfdBest)) return s;
                    // the same question for a pair that has just met: EA's table goes on to the next state that fits
                    LongTermRelationshipTypes best = StateOrig(bits, liking, now, SimClock.CurrentTime(), a, b);
                    FfdDone(best == LongTermRelationshipTypes.BestFriend, kFfdBest);
                    if (best == LongTermRelationshipTypes.BestFriend) return best;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfdBest + 2]++; }
                return s;
            }
            public static LongTermRelationshipTypes StateOrig(LongTermRelationship.InteractionBits bits, float liking, LongTermRelationshipTypes now, DateAndTime since, Genealogy a, Genealogy b) { return now; }
        }

        // ---- genieloveend ------------------------------------------------------------------------------------------------

        // The mark of the wish for love counts only for a romance. A Sim at boarding school: decayboarding (docs/3005) borrows the mark
        // for the length of EA's pass, so such a pair is left alone.
        static bool FfdGenieOver(Relationship r)
        {
            return r != null && !r.AreRomantic() && !r.SimDescriptionA.IsEnrolledInBoardingSchool() && !r.SimDescriptionB.IsEnrolledInBoardingSchool();
        }

        // Our copy of EA's step (EaSpread.cs DecayExcluded): is this marked pair spared?
        static bool FfdGenieSpares(Relationship r)
        {
            try
            {
                if (!FfdGenieOver(r) || !FfdTry("genieloveend", kFfdGenie)) return true;
                PatchCounters()[kFfdGenie + 1]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFfdGenie + 2]++; return true; }
        }

        public class FfdPassHook
        {
            public static void PassHook()
            {
                List<Relationship> off = new List<Relationship>();
                bool was = sFfdDecay;
                try
                {
                    try
                    {
                        foreach (KeyValuePair<SimDescription, Dictionary<SimDescription, Relationship>> kv in Relationship.sAllRelationships)
                            foreach (KeyValuePair<SimDescription, Relationship> p in kv.Value)
                                if (kv.Key.SimDescriptionId < p.Key.SimDescriptionId && (bool)sFfdGenieF.GetValue(p.Value) && !FfdGenieSpares(p.Value)) off.Add(p.Value);
                        foreach (Relationship r in off) sFfdGenieF.SetValue(r, false);
                    }
                    catch (ResetException) { throw; }
                    catch (Exception) { PatchCounters()[kFfdGenie + 2]++; }
                    sFfdDecay = true;
                    PassOrig();
                }
                finally
                {
                    sFfdDecay = was;
                    foreach (Relationship r in off) sFfdGenieF.SetValue(r, true);
                }
            }
            public static void PassOrig() { }
        }

        // ---- coparentkeep, inlawkeep, oldflirtgone -----------------------------------------------------------------------

        static bool FfdParents(Genealogy a, Genealogy b)
        {
            foreach (Genealogy c in a.Children) if (b.Children.Contains(c)) return true;
            return false;
        }

        static bool FfdInLaws(Genealogy a, Genealogy b)
        {
            return Genealogy.IsParentInLaw(a, b) || Genealogy.IsParentInLaw(b, a) || Genealogy.IsSiblingInLaw(a, b) || a.IsStepRelated(b);
        }

        // Asked for every pair at liking 0 in the midnight fade, by both passes. away: EA drops the pair after three days.
        static bool FfdAway(Relationship r, bool away)
        {
            int slot = kFfdFlirt;
            try
            {
                LongTermRelationship l = r.LTR;
                // Only when the fade brought the pair to 0 in this step: what an old save has at 0 already stays as it is.
                bool zero = sFfdDecay && l.LastChange != 0f && l.LastLikingChangeWhen == (int)SimClock.ElapsedTime(TimeUnit.Minutes);
                if (FfdFlirtOver(l.LTRInteractionBits, l.CurrentLTR, zero) && FfdTry("oldflirtgone", kFfdFlirt))
                {
                    l.RemoveInteractionBit(LongTermRelationship.InteractionBits.Romantic);
                    FfdDone(!l.HasInteractionBit(LongTermRelationship.InteractionBits.Romantic), kFfdFlirt);
                }
                if (!away) return false;
                Genealogy a = r.SimDescriptionA.Genealogy, b = r.SimDescriptionB.Genealogy;
                slot = kFfdParent;
                if (FfdParents(a, b) && FfdTry("coparentkeep", kFfdParent)) { PatchCounters()[kFfdParent + 1]++; return false; }
                slot = kFfdInLaw;
                if (FfdInLaws(a, b) && FfdTry("inlawkeep", kFfdInLaw)) { PatchCounters()[kFfdInLaw + 1]++; return false; }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[slot + 2]++; }
            return away;
        }

        public class FfdAwayHook
        {
            public bool AwayHook() { return FfdAway((Relationship)(object)this, AwayOrig()); }
            public bool AwayOrig() { return false; }
        }

        // ---- bestfriendwish ----------------------------------------------------------------------------------------------

        // A friend at least as close as the state asked for, by EA's own score (as EA's helper for "Be Best Friends" does it).
        static bool FfdFriendAtLeast(SimDescription a, SimDescription b, LongTermRelationshipTypes least)
        {
            Relationship r = a == null || b == null ? null : Relationship.Get(a, b, false);
            LTRData d = r == null ? null : LTRData.Get(r.LTR.CurrentLTR);
            return d != null && d.IsFriendly && d.Score >= LTRData.Get(least).Score;
        }

        static bool FfdGuestCounts(Event e, Sim owner)
        {
            PartyEvent p = e as PartyEvent;
            Sim guest = p == null || !(p.Party is WeddingParty) ? null : p.TargetObject as Sim;
            return guest != null && owner != null && FfdFriendAtLeast(owner.SimDescription, guest.SimDescription, LongTermRelationshipTypes.BestFriend);
        }

        static bool FfdGoodCounts(Event e, Sim owner)
        {
            RelationshipEvent r = e as RelationshipEvent;
            return r != null && owner != null && FfdFriendAtLeast(owner.SimDescription, r.TargetSimDescription as SimDescription, LongTermRelationshipTypes.GoodFriend);
        }

        delegate FeedbackResult FfdDreamHelper(Event e, ActiveDreamNode node, LongTermRelationshipTypes state, bool higher);
        delegate ChallengeFeedbackResult FfdChalHelper(Event e, ChallengeNode node, LongTermRelationshipTypes state, bool higher, Sim owner);
        static FfdDreamHelper sFfdDream;
        static FfdChalHelper sFfdChal;

        static bool FfdWishTry(bool counts)
        {
            try { return counts && FfdTry("bestfriendwish", kFfdWish); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kFfdWish + 2]++; return false; }
        }

        public class FfdDreamGoodHook
        {
            public static FeedbackResult GoodHook(Event e, ActiveDreamNode node)
            {
                FeedbackResult f = GoodOrig(e, node);
                if (f.Result) return f;
                try
                {
                    if (!FfdGoodCounts(e, node.Owner)) return f;
                    if (sFfdDream == null) sFfdDream = (FfdDreamHelper)Bind(typeof(FfdDreamHelper), null, typeof(Sims3.Gameplay.Objects.DreamsAndPromises.DreamsAndPromisesDelegateFunctions).GetMethod("BeLTRWithSimFeedbackHelper", kFfdAll));
                    FeedbackResult g = sFfdDream(e, node, LongTermRelationshipTypes.GoodFriend, true);  // as "Be Best Friends" is asked; it also asks who is meant
                    if (!g.Result || !FfdTry("bestfriendwish", kFfdWish)) return f;
                    PatchCounters()[kFfdWish + 1]++;
                    return g;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfdWish + 2]++; }
                return f;
            }
            public static FeedbackResult GoodOrig(Event e, ActiveDreamNode node) { return null; }
        }

        public class FfdDreamInviteHook
        {
            public static FeedbackResult InviteHook(Event e, ActiveDreamNode node)
            {
                FeedbackResult f = InviteOrig(e, node);
                if (f.Result || !FfdWishTry(FfdGuestCounts(e, node.Owner))) return f;
                PatchCounters()[kFfdWish + 1]++;
                return new FeedbackResult(true);
            }
            public static FeedbackResult InviteOrig(Event e, ActiveDreamNode node) { return null; }
        }

        public class FfdChalGoodHook
        {
            public static ChallengeFeedbackResult GoodHook(Event e, ChallengeNode node, Sim Owner)
            {
                ChallengeFeedbackResult f = GoodOrig(e, node, Owner);
                if (f.Result) return f;
                try
                {
                    if (!FfdGoodCounts(e, Owner)) return f;
                    if (sFfdChal == null) sFfdChal = (FfdChalHelper)Bind(typeof(FfdChalHelper), null, typeof(Sims3.Gameplay.Objects.ChallengeDelegates.ChallengeDelegateFunctions).GetMethod("BeLTRWithSimFeedbackHelper", kFfdAll));
                    ChallengeFeedbackResult g = sFfdChal(e, node, LongTermRelationshipTypes.GoodFriend, true, Owner);
                    if (!g.Result || !FfdTry("bestfriendwish", kFfdWish)) return f;
                    PatchCounters()[kFfdWish + 1]++;
                    return g;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kFfdWish + 2]++; }
                return f;
            }
            public static ChallengeFeedbackResult GoodOrig(Event e, ChallengeNode node, Sim Owner) { return null; }
        }

        public class FfdChalInviteHook
        {
            public static ChallengeFeedbackResult InviteHook(Event e, ChallengeNode node, Sim Owner)
            {
                ChallengeFeedbackResult f = InviteOrig(e, node, Owner);
                if (f.Result || !FfdWishTry(FfdGuestCounts(e, Owner))) return f;
                PatchCounters()[kFfdWish + 1]++;
                return new ChallengeFeedbackResult(true);
            }
            public static ChallengeFeedbackResult InviteOrig(Event e, ChallengeNode node, Sim Owner) { return null; }
        }

        // ---- oldfriendtopic ----------------------------------------------------------------------------------------------

        static List<LongTermRelationship> sFfdLent;
        static List<LongTermRelationshipTypes> sFfdLentState;

        // Both places of the social look for the state "Old Friend". For the length of the call best friends who have been friends
        // that long carry it (the field only: no event, no change of state). Nothing pauses in between.
        static bool FfdLend(object definition, Sim a, bool count)
        {
            try
            {
                if (sFfdLent != null || a == null || definition == null || definition.GetType() != sFfdTopicDef || sFfdTopicF.GetValue(definition).ToString() != "OldFriends") return false;
                int days = LTRData.Get(LongTermRelationshipTypes.OldFriend).RelationshipLength;
                List<LongTermRelationship> l = new List<LongTermRelationship>();
                bool any = false;
                foreach (Relationship r in Relationship.Get(a.SimDescription))
                {
                    LongTermRelationshipTypes s = r.LTR.CurrentLTR;
                    if (s == LongTermRelationshipTypes.OldFriend) any = true;
                    if ((s == LongTermRelationshipTypes.BestFriend || s == LongTermRelationshipTypes.BestFriendsForever) && !r.IsPetRel && (int)SimClock.ElapsedTime(TimeUnit.Days, r.LTR.WhenStateStarted) >= days) l.Add(r.LTR);
                }
                if (l.Count == 0) return false;
                if (!ShortcutOn("oldfriendtopic")) { if (count && !any) PatchCounters()[kFfdTopic]++; return false; }
                sFfdLent = l;
                sFfdLentState = new List<LongTermRelationshipTypes>();
                foreach (LongTermRelationship t in l) { sFfdLentState.Add(t.CurrentLTR); sFfdState.SetValue(t, LongTermRelationshipTypes.OldFriend); }
                if (count && !any) PatchCounters()[kFfdTopic + 1]++;
                return true;
            }
            catch (ResetException) { FfdGiveBack(); throw; }
            catch (Exception) { PatchCounters()[kFfdTopic + 2]++; FfdGiveBack(); return false; }
        }

        static void FfdGiveBack()
        {
            if (sFfdLent == null) return;
            for (int i = 0; i < sFfdLentState.Count; i++) sFfdState.SetValue(sFfdLent[i], sFfdLentState[i]);
            sFfdLent = null;
        }

        public class FfdTopicTestHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip)
            {
                bool lent = FfdLend(this, a, true);
                try { return TestOrig(a, target, isAutonomous, ref tip); }
                finally { if (lent) FfdGiveBack(); }
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tip) { return false; }
        }

        public class FfdTopicBalloonHook
        {
            public ThoughtBalloonManager.BalloonData BalloonHook(string actionKey, Sim actor, Sim target, ActiveTopic topic)
            {
                bool lent = FfdLend(((InteractionInstance)(object)this).InteractionDefinition, actor, false);
                try { return BalloonOrig(actionKey, actor, target, topic); }
                finally { if (lent) FfdGiveBack(); }
            }
            public ThoughtBalloonManager.BalloonData BalloonOrig(string actionKey, Sim actor, Sim target, ActiveTopic topic) { return null; }
        }

        internal static bool FfdRows()
        {
            const LongTermRelationship.InteractionBits rom = LongTermRelationship.InteractionBits.Romantic, met = LongTermRelationship.InteractionBits.HasMet;
            return FfdTurnsDistant(true, true, false, false, 39f, 40f) && !FfdTurnsDistant(false, true, false, false, 39f, 40f) && !FfdTurnsDistant(true, true, false, false, 40f, 40f)
                && !FfdTurnsDistant(true, true, true, false, 39f, 40f) && !FfdTurnsDistant(true, false, false, false, 39f, 40f) && !FfdTurnsDistant(true, true, false, true, 39f, 40f)
                && FfdHidesBest(LongTermRelationshipTypes.OldFriend, 80f, 80f) && !FfdHidesBest(LongTermRelationshipTypes.OldFriend, 79f, 80f) && !FfdHidesBest(LongTermRelationshipTypes.BestFriendsForever, 90f, 80f)
                && FfdFlirtOver(rom | met, LongTermRelationshipTypes.Acquaintance, true) && !FfdFlirtOver(rom | met, LongTermRelationshipTypes.Acquaintance, false) && !FfdFlirtOver(met, LongTermRelationshipTypes.Acquaintance, true)
                && !FfdFlirtOver(rom | LongTermRelationship.InteractionBits.Propose, LongTermRelationshipTypes.Acquaintance, true) && !FfdFlirtOver(rom | met, LongTermRelationshipTypes.Ex, true);
        }
    }
}
