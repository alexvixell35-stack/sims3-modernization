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
        const int kKwdorToad = 122770, kKwdorFan = 122780, kKwdorCat = 122790, kKwdorGift = 122800;  // would (off) / done (on) / errors each
        const string kKwdorKiss = "Kiss the Toad";
        const BindingFlags kKwdorStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        static readonly Type sKwdorPresent = typeof(CatHuntingComponent).GetNestedType("PresentTo", BindingFlags.Public | BindingFlags.NonPublic),
            sKwdorGive = typeof(Sim).GetNestedType("GiveAwaySimoleons", BindingFlags.Public | BindingFlags.NonPublic),
            sKwdorGiveDef = sKwdorGive == null ? null : sKwdorGive.GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic),
            sKwdorDonateDef = typeof(CityHall.DonateToPlanTheFutureFund).GetNestedType("Definition", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sKwdorShown = typeof(CatHuntingComponent).GetField("mHasBeenPresented", kInstAll),
            sKwdorJig = sKwdorGive == null ? null : sKwdorGive.GetField("mJig", kInstAll),
            sKwdorSums = sKwdorGive == null ? null : sKwdorGive.GetField("kValuesToGive", kKwdorStatic),
            sKwdorLiking = sKwdorGive == null ? null : sKwdorGive.GetField("kChangeToLTR", kKwdorStatic),
            sKwdorGiveCost = sKwdorGiveDef == null ? null : sKwdorGiveDef.GetField("mCost", kInstAll),
            sKwdorDonateCost = sKwdorDonateDef == null ? null : sKwdorDonateDef.GetField("mCost", kInstAll);

        static void ApplyKeptWord()
        {
            Patch(typeof(SocialCallback), "OnAskForToadKiss", typeof(KwdorToadHook), "AskHook", "AskOrig");
            if (sCfOwner == null) AppliedLog().Add("fansgreet: not found: Celebrity.mOwner");
            else Patch(typeof(Celebrity), "OnSimReactedPositive", typeof(KwdorFanHook), "CheerHook", "CheerOrig");
            if (sKwdorPresent == null || sKwdorShown == null) AppliedLog().Add("catpresentagain: not found: CatHuntingComponent.PresentTo or mHasBeenPresented");
            else if (Patch(sKwdorPresent, "DoLtrAdjustment", new Type[] { typeof(bool) }, typeof(KwdorCatLikeHook), "LikeHook", "LikeOrig"))  // without it every catch would count as unseen
                Patch(sKwdorPresent, "Run", Type.EmptyTypes, typeof(KwdorCatHook), "RunHook", "RunOrig");
            if (sKwdorJig == null || sKwdorSums == null || sKwdorLiking == null || sKwdorGiveCost == null) AppliedLog().Add("giftfunds: not found: members of Sim.GiveAwaySimoleons");
            else Patch(sKwdorGive, "Run", Type.EmptyTypes, typeof(KwdorGiftHook), "RunHook", "RunOrig");
            if (sKwdorDonateCost == null) AppliedLog().Add("giftfunds: not found: CityHall.DonateToPlanTheFutureFund.Definition.mCost");
            else Patch(typeof(CityHall.DonateToPlanTheFutureFund), "InRabbitHole", Type.EmptyTypes, typeof(KwdorDonateHook), "GiveHook", "GiveOrig");
        }

        // ---- toadkiss --------------------------------------------------------------------------------------------------

        // The kiss EA would refuse for the liking alone, else null.
        static InteractionInstance KwdorKiss(Sim toad, Sim kisser)
        {
            if (toad == null || kisser == null) return null;
            ActionData kiss = ActionData.Get(kKwdorKiss);
            Relationship r = Relationship.Get(kisser, toad, false);
            if (kiss == null || r == null || r.LTR.Liking >= kiss.LTRMin) return null;
            SocialInteractionA.Definition d = new SocialInteractionA.Definition(kKwdorKiss, new string[0], null, false);
            d.ChecksToSkip = ActionData.ChecksToSkip.LTRLevels;
            InteractionInstance i = d.CreateInstance(toad, kisser, new InteractionPriority(InteractionPriorityLevel.High), false, true);
            return i != null && i.Test() ? i : null;
        }

        public class KwdorToadHook
        {
            public static void AskHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                try
                {
                    InteractionInstance kiss = KwdorKiss(actor, target);
                    if (kiss != null)
                    {
                        if (!ShortcutOn("toadkiss")) PatchCounters()[kKwdorToad]++;
                        else if (target.InteractionQueue.Add(kiss)) { PatchCounters()[kKwdorToad + 1]++; return; }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKwdorToad + 2]++; }
                AskOrig(actor, target, interaction, topic, i);
            }
            public static void AskOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { } // receives SocialCallback.OnAskForToadKiss
        }

        // ---- fansgreet -------------------------------------------------------------------------------------------------

        static InteractionInstance sKwdorGreeting;  // the last greeting ordered here: one admirer at a time

        static InteractionInstance KwdorGreeting(Sim star, Sim fan, string social, bool own)
        {
            return new SocialInteractionA.Definition(social, null, null, own).CreateInstance(star, fan, new InteractionPriority(Celebrity.kSocialAfterPositiveReactionPriority), own, true);
        }

        // EA's answer to the greeting it orders itself. Everything else it asks of such a greeting (awake, no order of the player running, not eating or on the toilet, no
        // talk with the selected Sim, near enough, guest rights, stars) comes before Social_AD_Autonomous, so that answer means: only the mark is in the way.
        static InteractionTestResult KwdorGreetRule(Sim star, Sim fan, string social)
        {
            SocialInteractionA.Definition d = new SocialInteractionA.Definition(social, null, null, true);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(d, star), fan, new InteractionPriority(Celebrity.kSocialAfterPositiveReactionPriority), true, true);
            GreyedOutTooltipCallback why = null;
            return d.Test(ref p, ref why);
        }

        static bool KwdorGreetingComes(Sim star)
        {
            InteractionInstance g = sKwdorGreeting;
            if (g == null || g.Target != star) return false;
            Sim fan = g.InstanceActor;
            return fan != null && !fan.HasBeenDestroyed && fan.InteractionQueue != null && fan.InteractionQueue.HasInteraction(g);
        }

        // Is he left in peace: at work, in a talk, in a room somebody wants for himself, with an order of the player waiting, or another admirer on the way?
        static bool KwdorStarBusy(Sim star)
        {
            if (star.Conversation != null || KwdorGreetingComes(star)) return true;
            if (star.Occupation != null && star.Occupation.IsAtWork) return true;
            List<PrivacySituation> shut = star.LotCurrent == null ? null : star.LotCurrent.GetRoomPrivacySituations(star.RoomId);
            if (shut != null && shut.Count > 0) return true;
            foreach (InteractionInstance i in star.InteractionQueue.InteractionList)
                if (i != null && i.GetPriority().Level >= InteractionPriorityLevel.UserDirected) return true;
            return false;
        }

        static bool KwdorMayGreet(Sim star, Sim fan, string social)
        {
            return !KwdorStarBusy(star) && KwdorGreetRule(star, fan, social) == InteractionTestResult.Social_AD_Autonomous;
        }

        // EA's draw after a cheer, with EA's numbers: does the admirer come over, and for an autograph or a greeting?
        static void KwdorComeOver(Sim star, Sim fan)
        {
            if (!RandomUtil.RandomChance01(Celebrity.kChanceOfSimsInteractingAfterReactingPositively)) return;
            if (Sim.SignAutographTest(star, AutographType.Individual) && RandomUtil.RandomChance01(Celebrity.kChanceAskForAutographVsSocialAfterPositiveReaction))
            {
                Sim.PushAskForAutograph(fan, star, AutographType.Individual, new InteractionPriority(InteractionPriorityLevel.NonCriticalNPCBehavior), Sim.AskForAutographState.Excited);
                return;
            }
            string social = RandomUtil.GetRandomStringFromList(Celebrity.kSocialsAfterPositiveReaction);
            if (KwdorGreetRule(star, fan, social) != InteractionTestResult.Social_AD_Autonomous)
            {
                fan.InteractionQueue.AddNextIfPossible(KwdorGreeting(star, fan, social, true));  // the mark is not in the way: EA's own order, which the queue takes or refuses as ever
                return;
            }
            if (KwdorStarBusy(star)) return;
            InteractionInstance g = KwdorGreeting(star, fan, social, false);
            if (g == null || !fan.InteractionQueue.AddNextIfPossible(g)) return;
            sKwdorGreeting = g;
            PatchCounters()[kKwdorFan + 1]++;
        }

        public class KwdorFanHook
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
                    if (on) KwdorComeOver(star, reactor);
                    else if (Celebrity.kSocialsAfterPositiveReaction.Length > 0 && KwdorMayGreet(star, reactor, Celebrity.kSocialsAfterPositiveReaction[0])) PatchCounters()[kKwdorFan]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKwdorFan + 2]++; }
            }
            public void CheerOrig(Sim reactor, GameObject target, Celebrity.ReactionToCelebrity reactionToCelebrity, bool succeeded) { } // receives Celebrity.OnSimReactedPositive
        }

        // ---- catpresentagain -------------------------------------------------------------------------------------------

        static object sKwdorReacted;  // the presentation that got a reaction; read right after EA's last lines, nothing waits in between

        // EA changes the friendship exactly when the petting, the nuzzle or the disgust went into the queue.
        public class KwdorCatLikeHook
        {
            public void LikeHook(bool goodReaction)
            {
                sKwdorReacted = this;
                LikeOrig(goodReaction);
            }
            public void LikeOrig(bool goodReaction) { } // receives PresentTo.DoLtrAdjustment
        }

        public class KwdorCatHook
        {
            public bool RunHook()
            {
                bool shown = RunOrig();
                bool seen = ReferenceEquals(sKwdorReacted, this);
                sKwdorReacted = null;
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    ICatPrey prey = i.Target as ICatPrey;
                    if (!shown || seen || i.Autonomous || prey == null || prey.HasBeenDestroyed || prey.CatHuntingComponent == null || !(bool)sKwdorShown.GetValue(prey.CatHuntingComponent)) return shown;
                    if (!ShortcutOn("catpresentagain")) { PatchCounters()[kKwdorCat]++; return shown; }
                    sKwdorShown.SetValue(prey.CatHuntingComponent, false);
                    PatchCounters()[kKwdorCat + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKwdorCat + 2]++; }
                return shown;
            }
            public bool RunOrig() { return false; } // receives CatHuntingComponent.PresentTo.Run
        }

        // ---- giftfunds -------------------------------------------------------------------------------------------------

        // The gift with the one question EA leaves out, asked when both stand there. EA walks, pays and animates in one piece, so the order of things is written again here.
        static bool KwdorGiveMoney(Interaction<Sim, Sim> gift)
        {
            Sim giver = gift.Actor, other = gift.Target;
            int cost = (int)sKwdorGiveCost.GetValue(gift.InteractionDefinition);
            SocialJigTwoPerson jig = GlobalFunctions.CreateObjectOutOfWorld("SocialJigTwoPerson") as SocialJigTwoPerson;
            sKwdorJig.SetValue(gift, jig);  // EA's Cleanup takes it away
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
                if (there && poor) PatchCounters()[kKwdorGift + 1]++;
                return false;
            }
            gift.StandardEntry();
            gift.BeginCommodityUpdates();
            gift.EnterStateMachine("GiveAwaySimoleons", "Enter", "x");
            gift.SetActor("y", other);
            giver.ModifyFunds(-cost);
            other.ModifyFunds(cost);
            int[] sums = (int[])sKwdorSums.GetValue(null);
            gift.AnimateSim(cost == sums[0] ? "checkSmall" : cost == sums[sums.Length - 1] ? "checkLarge" : "checkMedium");
            Relationship r = Relationship.Get(giver, other, false);
            if (r != null) r.LTR.UpdateLiking((int)sKwdorLiking.GetValue(null));
            gift.EndCommodityUpdates(true);
            gift.AnimateSim("Exit");
            other.AddExitReason(ExitReason.Finished);
            gift.StandardExit();
            return true;
        }

        public class KwdorGiftHook
        {
            public bool RunHook()
            {
                Interaction<Sim, Sim> gift = (Interaction<Sim, Sim>)(object)this;
                if (ShortcutOn("giftfunds")) return KwdorGiveMoney(gift);
                if (gift.Actor.FamilyFunds < (int)sKwdorGiveCost.GetValue(gift.InteractionDefinition)) PatchCounters()[kKwdorGift]++;
                return RunOrig();
            }
            public bool RunOrig() { return false; } // receives Sim.GiveAwaySimoleons.Run
        }

        public class KwdorDonateHook
        {
            public bool GiveHook()
            {
                try
                {
                    InteractionInstance i = (InteractionInstance)(object)this;
                    if (i.InstanceActor != null && i.InstanceActor.FamilyFunds < (int)sKwdorDonateCost.GetValue(i.InteractionDefinition))
                    {
                        PatchCounters()[ShortcutOn("giftfunds") ? kKwdorGift + 1 : kKwdorGift]++;
                        if (ShortcutOn("giftfunds")) return false;  // out of the city hall again: nothing paid, nothing counted
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKwdorGift + 2]++; }
                return GiveOrig();
            }
            public bool GiveOrig() { return false; } // receives CityHall.DonateToPlanTheFutureFund.InRabbitHole
        }
    }
}
