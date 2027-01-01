using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Four promises the game does not keep (docs/12694), all ON by default (EA bugs). No tuning change, nothing new in a save.
    // toadkiss: a Sim turned into a toad may ask anybody he gets on with from -50 up for a kiss, but the kiss the other agreed to needs a liking of 10 and is
    //   refused when it is put in the queue. Here this one order goes without the liking test. All other tests (ages, not a toad herself, asleep, away) stay.
    // fansgreet: after a cheer for a famous musician, politician or athlete EA rolls whether the admirer comes over, and orders "Greet Friendly" as the admirer's own
    //   idea. That greeting is marked "never on their own" for played Sims, so nobody came. Here it is ordered as EA's Sim.ForceSocial does, at EA's Autonomous priority,
    //   after EA's own test for a greeting of that kind, and one admirer at a time. EA's lines also serve the friends of a star celebrity (strangers get the star-struck
    //   reactions instead), so they come too.
    // catpresentagain: a catch counts as presented before EA knows whether the Sim is near and free enough to react. Here a player's order that nobody reacted to
    //   does not count. A cat's own idea still counts, so that it does not bring the same thing for ever.
    // giftfunds: the money is asked only when the menu is built. Here a gift also needs it on arrival, a donation to the future fund in the city hall.
    public static partial class Fixes
    {
        const int kKwToad = 122770, kKwFan = 122780, kKwCat = 122790, kKwGift = 122800;  // would (off) / done (on) / errors each
        const string kKwKiss = "Kiss the Toad";
        const BindingFlags kKwStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sKwPresent = typeof(CatHuntingComponent).GetNestedType("PresentTo", BindingFlags.Public | BindingFlags.NonPublic),
            sKwGive = typeof(Sim).GetNestedType("GiveAwaySimoleons", BindingFlags.Public | BindingFlags.NonPublic),
            sKwGiveDef = sKwGive == null ? null : sKwGive.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic),
            sKwDonateDef = typeof(CityHall.DonateToPlanTheFutureFund).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sKwShown = typeof(CatHuntingComponent).GetField("mHasBeenPresented", kInstAll),
            sKwJig = sKwGive == null ? null : sKwGive.GetField("mJig", kInstAll),
            sKwSums = sKwGive == null ? null : sKwGive.GetField("kValuesToGive", kKwStatic),
            sKwLiking = sKwGive == null ? null : sKwGive.GetField("kChangeToLTR", kKwStatic),
            sKwGiveCost = sKwGiveDef == null ? null : sKwGiveDef.GetField("mCost", kInstAll),
            sKwDonateCost = sKwDonateDef == null ? null : sKwDonateDef.GetField("mCost", kInstAll);

        static void ApplyKeptWord()
        {
            Patch(typeof(SocialCallback), "OnAskForToadKiss", typeof(KwToadHook), "AskHook", "AskOrig");
            if (sCfOwner == null) AppliedLog().Add("fansgreet: not found: Celebrity.mOwner");
            else Patch(typeof(Celebrity), "OnSimReactedPositive", typeof(KwFanHook), "CheerHook", "CheerOrig");
            if (sKwPresent == null || sKwShown == null) AppliedLog().Add("catpresentagain: not found: CatHuntingComponent.PresentTo or mHasBeenPresented");
            else if (Patch(sKwPresent, "DoLtrAdjustment", new Type[] { typeof(bool) }, typeof(KwCatLikeHook), "LikeHook", "LikeOrig"))  // without it every catch would count as unseen
                Patch(sKwPresent, "Run", Type.EmptyTypes, typeof(KwCatHook), "RunHook", "RunOrig");
            if (sKwJig == null || sKwSums == null || sKwLiking == null || sKwGiveCost == null) AppliedLog().Add("giftfunds: not found: members of Sim.GiveAwaySimoleons");
            else Patch(sKwGive, "Run", Type.EmptyTypes, typeof(KwGiftHook), "RunHook", "RunOrig");
            if (sKwDonateCost == null) AppliedLog().Add("giftfunds: not found: CityHall.DonateToPlanTheFutureFund.Definition.mCost");
            else Patch(typeof(CityHall.DonateToPlanTheFutureFund), "InRabbitHole", Type.EmptyTypes, typeof(KwDonateHook), "GiveHook", "GiveOrig");
        }

        // ---- toadkiss --------------------------------------------------------------------------------------------------

        // The kiss EA would refuse for the liking alone, else null.
        static InteractionInstance KwKiss(Sim toad, Sim kisser)
        {
            if (toad == null || kisser == null) return null;
            ActionData kiss = ActionData.Get(kKwKiss);
            Relationship r = Relationship.Get(kisser, toad, false);
            if (kiss == null || r == null || r.LTR.Liking >= kiss.LTRMin) return null;
            SocialInteractionA.Definition d = new SocialInteractionA.Definition(kKwKiss, new string[0], null, false);
            d.ChecksToSkip = ActionData.ChecksToSkip.LTRLevels;
            InteractionInstance i = d.CreateInstance(toad, kisser, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            return i != null && i.Test() ? i : null;
        }

        public class KwToadHook
        {
            public static void AskHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                try
                {
                    InteractionInstance kiss = KwKiss(actor, target);
                    if (kiss != null)
                    {
                        if (!ShortcutOn("toadkiss")) PatchCounters()[kKwToad]++;
                        else if (target.InteractionQueue.Add(kiss)) { PatchCounters()[kKwToad + 1]++; return; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKwToad + 2]++; }
                AskOrig(actor, target, interaction, topic, i);
            }
            public static void AskOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.OnAskForToadKiss
        }

        // ---- fansgreet -------------------------------------------------------------------------------------------------

        static InteractionInstance sKwGreeting;  // the last greeting ordered here: one admirer at a time

        static InteractionInstance KwGreeting(Sim star, Sim fan, string social, bool own)
        {
            return new SocialInteractionA.Definition(social, null, null, own).CreateInstance(star, fan, new InteractionPriority(Celebrity.kSocialAfterPositiveReactionPriority), own, true);
        }

        // EA's answer to the greeting it orders itself. Everything else it asks of such a greeting (awake, no order of the player running, not eating or on the toilet, no
        // talk with the selected Sim, near enough, guest rights, stars) comes before Social_AD_Autonomous, so that answer means: only the mark is in the way.
        static InteractionTestResult KwGreetRule(Sim star, Sim fan, string social)
        {
            SocialInteractionA.Definition d = new SocialInteractionA.Definition(social, null, null, true);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, star), fan, new InteractionPriority(Celebrity.kSocialAfterPositiveReactionPriority), true, true);
            GreyedOutTooltipCallback why = null;
            return d.Test(ref p, ref why);
        }

        static bool KwGreetingComes(Sim star)
        {
            InteractionInstance g = sKwGreeting;
            if (g == null || g.Target != star) return false;
            Sim fan = g.InstanceActor;
            return fan != null && !fan.HasBeenDestroyed && fan.InteractionQueue != null && fan.InteractionQueue.HasInteraction(g);
        }

        // Is he left in peace: at work, in a talk, in a room somebody wants for himself, with an order of the player waiting, or another admirer on the way?
        static bool KwStarBusy(Sim star)
        {
            if (star.Conversation != null || KwGreetingComes(star)) return true;
            if (star.Occupation != null && star.Occupation.IsAtWork) return true;
            List<PrivacySituation> shut = star.LotCurrent == null ? null : star.LotCurrent.GetRoomPrivacySituations(star.RoomId);
            if (shut != null && shut.Count > 0) return true;
            foreach (InteractionInstance i in star.InteractionQueue.InteractionList)
                if (i != null && i.GetPriority().Level >= InteractionPriorityLevel.UserDirected) return true;
            return false;
        }

        static bool KwMayGreet(Sim star, Sim fan, string social)
        {
            return !KwStarBusy(star) && KwGreetRule(star, fan, social) == InteractionTestResult.Social_AD_Autonomous;
        }

        // EA's draw after a cheer, with EA's numbers: does the admirer come over, and for an autograph or a greeting?
        static void KwComeOver(Sim star, Sim fan)
        {
            if (!RandomUtil.RandomChance01(Celebrity.kChanceOfSimsInteractingAfterReactingPositively)) return;
            if (Sim.SignAutographTest(star, AutographType.Individual) && RandomUtil.RandomChance01(Celebrity.kChanceAskForAutographVsSocialAfterPositiveReaction))
            {
                Sim.PushAskForAutograph(fan, star, AutographType.Individual, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), Sim.AskForAutographState.Excited);
                return;
            }
            string social = RandomUtil.GetRandomStringFromList(Celebrity.kSocialsAfterPositiveReaction);
            if (KwGreetRule(star, fan, social) != InteractionTestResult.Social_AD_Autonomous)
            {
                fan.InteractionQueue.AddNextIfPossible(KwGreeting(star, fan, social, true));  // the mark is not in the way: EA's own order, which the queue takes or refuses as ever
                return;
            }
            if (KwStarBusy(star)) return;
            InteractionInstance g = KwGreeting(star, fan, social, false);
            if (g == null || !fan.InteractionQueue.AddNextIfPossible(g)) return;
            sKwGreeting = g;
            PatchCounters()[kKwFan + 1]++;
        }

        public class KwFanHook
        {
            public void CheerHook(Sim reactor, GameObject target, Celebrity.ReactionToCelebrity reactionToCelebrity, bool succeeded)
            {
                Sim star = sCfOwner.GetValue(this) as Sim;
                // only a townsperson who cheers for a played Sim: for two townspeople EA's own greeting works
                if (!succeeded || reactionToCelebrity != Celebrity.ReactionToCelebrity.BaseGameNoticedCelebrity || star == null || reactor == null || !star.IsSelectable || reactor.IsSelectable)
                {
                    CheerOrig(reactor, target, reactionToCelebrity, succeeded);
                    return;
                }
                bool on = ShortcutOn("fansgreet");
                float chance = Celebrity.kChanceOfSimsInteractingAfterReactingPositively;
                if (on) Celebrity.kChanceOfSimsInteractingAfterReactingPositively = 0f;  // EA's part without the draw; nothing in it waits, so nobody else sees the 0
                try { CheerOrig(reactor, target, reactionToCelebrity, succeeded); }
                finally { Celebrity.kChanceOfSimsInteractingAfterReactingPositively = chance; }
                try
                {
                    if (on) KwComeOver(star, reactor);
                    else if (Celebrity.kSocialsAfterPositiveReaction.Length > 0 && KwMayGreet(star, reactor, Celebrity.kSocialsAfterPositiveReaction[0])) PatchCounters()[kKwFan]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKwFan + 2]++; }
            }
            public void CheerOrig(Sim reactor, GameObject target, Celebrity.ReactionToCelebrity reactionToCelebrity, bool succeeded) { } // receives Celebrity.OnSimReactedPositive
        }

        // ---- catpresentagain -------------------------------------------------------------------------------------------

        static object sKwReacted;  // the presentation that got a reaction; read right after EA's last lines, nothing waits in between

        // EA changes the friendship exactly when the petting, the nuzzle or the disgust went into the queue.
        public class KwCatLikeHook
        {
            public void LikeHook(bool goodReaction)
            {
                sKwReacted = this;
                LikeOrig(goodReaction);
            }
            public void LikeOrig(bool goodReaction) { } // receives PresentTo.DoLtrAdjustment
        }

        public class KwCatHook
        {
            public bool RunHook()
            {
                bool shown = RunOrig();
                bool seen = ReferenceEquals(sKwReacted, this);
                sKwReacted = null;
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    ICatPrey prey = i.Target as ICatPrey;
                    if (!shown || seen || i.Autonomous || prey == null || prey.HasBeenDestroyed || prey.CatHuntingComponent == null || !(bool)sKwShown.GetValue(prey.CatHuntingComponent)) return shown;
                    if (!ShortcutOn("catpresentagain")) { PatchCounters()[kKwCat]++; return shown; }
                    sKwShown.SetValue(prey.CatHuntingComponent, false);
                    PatchCounters()[kKwCat + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKwCat + 2]++; }
                return shown;
            }
            public bool RunOrig() { return false; } // receives CatHuntingComponent.PresentTo.Run
        }

        // ---- giftfunds -------------------------------------------------------------------------------------------------

        // The gift with the one question EA leaves out, asked when both stand there. EA walks, pays and animates in one piece, so the order of things is written again here.
        static bool KwGiveMoney(Interaction<Sim, Sim> gift)
        {
            Sim giver = gift.Actor, other = gift.Target;
            int cost = (int)sKwGiveCost.GetValue(gift.InteractionDefinition);
            SocialJigTwoPerson jig = GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as SocialJigTwoPerson;
            sKwJig.SetValue(gift, jig);  // EA's Cleanup takes it away
            Vector3 pos = other.Position, fwd = other.ForwardVector;
            if (jig == null || !GlobalFunctions.FindGoodLocationNearby(other, ref pos, ref fwd)) return false;
            jig.SetPosition(pos);
            jig.SetForward(fwd);
            jig.AddToWorld();
            jig.SetOpacity(0f, 0f);
            jig.RegisterParticipants(other, giver);
            Sim.BeGivenSimoleons half = Sim.BeGivenSimoleons.Singleton.CreateInstance(giver, other, new InteractionPriority(InteractionPriorityLevel.UserDirected), true, false) as Sim.BeGivenSimoleons;
            if (half == null) return false;
            half.Jig = jig;
            if (!other.InteractionQueue.AddNext(half)) return false;
            bool there = giver.DoRoute(jig.RouteToJigB(giver));
            while (there && !half.RoutingComplete && other.InteractionQueue.HasInteraction(half) && !giver.HasExitReason(ExitReason.Default)) Simulator.Sleep(1u);
            bool poor = giver.FamilyFunds < cost;
            if (!there || poor || !other.InteractionQueue.HasInteraction(half) || giver.HasExitReason(ExitReason.Default))
            {
                other.InteractionQueue.CancelInteraction(half, false);
                if (there && poor) PatchCounters()[kKwGift + 1]++;
                return false;
            }
            gift.StandardEntry();
            gift.BeginCommodityUpdates();
            gift.EnterStateMachine("GiveAwaySimoleons", "Enter", "x");
            gift.SetActor("y", other);
            giver.ModifyFunds(-cost);
            other.ModifyFunds(cost);
            int[] sums = (int[])sKwSums.GetValue(null);
            gift.AnimateSim(cost == sums[0] ? "checkSmall" : cost == sums[sums.Length - 1] ? "checkLarge" : "checkMedium");
            Relationship r = Relationship.Get(giver, other, false);
            if (r != null) r.LTR.UpdateLiking((int)sKwLiking.GetValue(null));
            gift.EndCommodityUpdates(true);
            gift.AnimateSim("Exit");
            other.AddExitReason(ExitReason.Finished);
            gift.StandardExit();
            return true;
        }

        public class KwGiftHook
        {
            public bool RunHook()
            {
                Interaction<Sim, Sim> gift = (Interaction<Sim, Sim>)(object)this;
                if (ShortcutOn("giftfunds")) return KwGiveMoney(gift);
                if (gift.Actor.FamilyFunds < (int)sKwGiveCost.GetValue(gift.InteractionDefinition)) PatchCounters()[kKwGift]++;
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives Sim.GiveAwaySimoleons.Run
        }

        public class KwDonateHook
        {
            public bool GiveHook()
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    if (i.InstanceActor != null && i.InstanceActor.FamilyFunds < (int)sKwDonateCost.GetValue(i.InteractionDefinition))
                    {
                        PatchCounters()[ShortcutOn("giftfunds") ? kKwGift + 1 : kKwGift]++;
                        if (ShortcutOn("giftfunds")) return false;  // out of the city hall again: nothing paid, nothing counted
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKwGift + 2]++; }
                return GiveOrig();
            }
            public bool GiveOrig() { return false; } // receives CityHall.DonateToPlanTheFutureFund.InRabbitHole
        }
    }
}
