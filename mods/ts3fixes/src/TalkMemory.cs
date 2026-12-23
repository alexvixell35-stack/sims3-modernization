using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Controller;
using Sims3.Gameplay.ThoughtBalloons;

namespace Ts3Fixes
{
    // What Sims remember of a talk and show after it (docs/10002). Seven switches, all ON. No tuning value changes.
    // [verified, decompiled]. Counters are would / fixed / errors.
    public static partial class Fixes
    {
        const int kTkmTrait = 87120, kTkmMood = 87123, kTkmWorn = 87126, kTkmIcon = 87129, kTkmLecture = 87132, kTkmReact = 87135, kTkmChild = 87138;

        const BindingFlags kTkmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). TkmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool TkmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void TkmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool TkmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sTkmSim = typeof(SocialComponent).GetField("mSim", kTkmAll);
        static readonly FieldInfo sTkmWish = typeof(SocialComponent).GetField("mPlayerIntendedSocialCommodityTypes", kTkmAll);

        static void ApplyTalkMemory()
        {
            if (ShortcutOn("traitlearned"))
                Patch(typeof(InformationLearnedAboutSim), "LearnTrait", new Type[] { typeof(TraitNames), typeof(SimDescription), typeof(SimDescription) }, typeof(TkmTraitHook), "LearnHook", "LearnOrig");
            bool mood = ShortcutOn("orderedmoodends") && TkmHave("orderedmoodends", sTkmWish, "SocialComponent.mPlayerIntendedSocialCommodityTypes");
            if (mood || ShortcutOn("childleavestalk"))
                Patch(typeof(Conversation), "RemoveSim", new Type[] { typeof(Sim) }, typeof(TkmLeaveHook), "RemoveHook", "RemoveOrig");  // for orderedmoodends
            if (ShortcutOn("wornjokes") && TkmHave("wornjokes", sTkmSim, "SocialComponent.mSim"))
                Patch(typeof(SocialComponent), "SocialScore", new Type[] { typeof(Sim), typeof(Relationship), typeof(string), typeof(ActiveTopic) }, typeof(TkmScoreHook), "ScoreHook", "ScoreOrig");
            if (ShortcutOn("friendicon"))
            {
                Patch(typeof(SocialInteractionA), "UpdateConversationAfterSocialAnimationFinished", null, typeof(TkmIconHook), "PlayedHook", "PlayedOrig");
                Patch(typeof(SocialInteractionA), "CallProceduralEffectAfterUpdate", Type.EmptyTypes, typeof(TkmIconHook), "EffectHook", "EffectOrig");
            }
            if (ShortcutOn("daylecture"))
                Patch(typeof(SocialCallback), "OnTeenLectured", new Type[] { typeof(Sim), typeof(Sim), typeof(string), typeof(ActiveTopic), typeof(InteractionInstance) }, typeof(TkmLectureHook), "LectureHook", "LectureOrig");
            if (ShortcutOn("badtalkreact") && TkmHave("badtalkreact", sTkmSim, "SocialComponent.mSim"))
            {
                Patch(typeof(Sim), "PlayReaction", new Type[] { typeof(ReactionTypes), typeof(ReactionSpeed) }, typeof(TkmPlayHook), "PlayHook", "PlayOrig");
                Patch(typeof(SocialInteractionA), "Cleanup", Type.EmptyTypes, typeof(TkmCleanHook), "CleanHook", "CleanOrig");
                Patch(typeof(TraitFunctions), "TraitReactionToFinishingConversationNegatively", new Type[] { typeof(Sim), typeof(ReactionSpeed) }, typeof(TkmEndHook), "EndHook", "EndOrig");
                Patch(typeof(SocialComponent), "LeaveConversation", Type.EmptyTypes, typeof(TkmByeHook), "ByeHook", "ByeOrig");
            }
        }

        // ---- traitlearned --------------------------------------------------------------------------------------------------

        public class TkmTraitHook
        {
            // "actor learns this trait of targetSim": it belongs on the page about targetSim. EA writes a trait that the insulted
            // Sim learns about the other one on the page about the insulted Sim himself.
            public void LearnHook(TraitNames traitName, SimDescription actor, SimDescription targetSim)
            {
                InformationLearnedAboutSim me = (InformationLearnedAboutSim)(object)this, right = null;
                try
                {
                    Relationship r = actor != null && targetSim != null && actor != targetSim ? Relationship.Get(actor, targetSim, false) : null;
                    if (r != null && me == r.InformationAbout(actor)) right = r.InformationAbout(targetSim);
                    if (right == me || right != null && (me.KnowsTrait(traitName) && right.KnowsTrait(traitName) || !TkmTry("traitlearned", kTkmTrait))) right = null;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkmTrait + 2]++; }
                if (right == null) { LearnOrig(traitName, actor, targetSim); return; }
                bool had = me.KnowsTrait(traitName);
                right.LearnTrait(traitName, actor, targetSim);
                TkmDone(me.KnowsTrait(traitName) == had || actor.TraitManager.HasElement(traitName), kTkmTrait);  // both have it: EA tells each about the other
            }
            public void LearnOrig(TraitNames traitName, SimDescription actor, SimDescription targetSim) { }
        }

        // ---- orderedmoodends, childleavestalk -------------------------------------------------------------------------------

        // The last one left when somebody leaves a talk of two; null: others go on talking.
        static Sim TkmLast(List<Sim> talk, Sim leaves)
        {
            return talk.Count == 2 && talk.Contains(leaves) ? talk[talk[0] == leaves ? 1 : 0] : null;
        }

        static void TkmMoodEnds(Sim s)
        {
            if (s == null || s.SocialComponent == null) return;
            System.Collections.ICollection kept = sTkmWish.GetValue(s.SocialComponent) as System.Collections.ICollection;
            if (kept == null || kept.Count == 0 || !TkmTry("orderedmoodends", kTkmMood)) return;
            s.SocialComponent.ClearPlayerIntendedSocialCommodity();
            TkmDone(kept.Count == 0, kTkmMood);
        }

        static void TkmChildLeft(List<Sim> talk, Sim child)
        {
            if (child == null || child.SimDescription == null || !child.SimDescription.ChildOrBelow || !talk.Contains(child)) return;
            foreach (Sim s in talk)
                if (s != child && s != null && !s.HasBeenDestroyed && s.Motives != null && s.Motives.HasMotive(CommodityKind.TraitFamilyOriented) && TkmTry("childleavestalk", kTkmChild))
                {
                    s.Motives.SetMax(CommodityKind.TraitFamilyOriented);
                    TkmDone(s.Motives.HasMotive(CommodityKind.TraitFamilyOriented), kTkmChild);
                }
        }

        public class TkmLeaveHook
        {
            public void RemoveHook(Sim sim)
            {
                List<Sim> talk = null;
                try { talk = new List<Sim>(((Conversation)(object)this).Members); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkmMood + 2]++; }
                RemoveOrig(sim);
                if (talk == null) return;
                try { if (sTkmWish != null) TkmMoodEnds(TkmLast(talk, sim)); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkmMood + 2]++; }
                try { TkmChildLeft(talk, sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkmChild + 2]++; }
            }
            public void RemoveOrig(Sim sim) { }
        }

        // ---- wornjokes -----------------------------------------------------------------------------------------------------

        // What this social brings when it has been said too often: EA's own rule for this pair of Sims. Undefined: it has not worn
        // out for this Sim (Never Dull, Charismatic, a child), or something else decides.
        static CommodityTypes TkmWornResult(Sim s, Sim other, string key, ActiveTopic topic)
        {
            if (!s.IsHuman || !other.IsHuman) return CommodityTypes.Undefined;
            SocialRuleLHS rule = Conversation.FindMostSuitableRule(s, other, other, key, topic);
            return rule != null && rule.Repetition == MaybeBool.True ? rule.STEffectCommodity : CommodityTypes.Undefined;
        }

        // A worn-out social is worth what it brings now, by EA's table, and never more than before.
        internal static float TkmWorth(float score, float result) { return result < score ? result : score; }

        public class TkmScoreHook
        {
            public float ScoreHook(Sim other, Relationship r, string interaction, ActiveTopic topic)
            {
                float score = ScoreOrig(other, r, interaction, topic);
                if (score <= 0f) return score;
                try
                {
                    SocialComponent c = (SocialComponent)(object)this;
                    if (c.GetNumChancesLeft(interaction) != 0) return score;
                    Sim s = sTkmSim.GetValue(c) as Sim;
                    if (other == null || s == null || s.HasTrait(TraitNames.Insane)) return score;  // EA: an Insane Sim does not mind
                    CommodityTypes brings = TkmWornResult(s, other, interaction, topic);
                    if (brings == CommodityTypes.Undefined) return score;
                    float worth = TkmWorth(score, CommodityTable.Get(c.GetDesiredSocialCommodity(other), brings));
                    if (worth == score || !TkmTry("wornjokes", kTkmWorn)) return score;
                    PatchCounters()[kTkmWorn + 1]++;
                    return worth;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkmWorn + 2]++; }
                return score;
            }
            public float ScoreOrig(Sim other, Relationship r, string interaction, ActiveTopic topic) { return 0f; }
        }

        // ---- friendicon ----------------------------------------------------------------------------------------------------

        // The relationship at the start of each social whose effects are still to come (they follow after the two are in step again).
        static readonly Dictionary<SocialInteractionA, LongTermRelationshipTypes> sTkmStart = new Dictionary<SocialInteractionA, LongTermRelationshipTypes>();

        // Does the social end with an effect of its own for the new relationship? EA's rule in SetSocialFeedback.
        internal static bool TkmShows(bool changed, bool goodSocial, bool goodState, bool hasEffect)
        {
            return changed && goodSocial == goodState && hasEffect;
        }

        static void TkmIcon(SocialInteractionA a, LongTermRelationshipTypes start)
        {
            if (a.Actor == null || a.Target == null || a.Actor.HasBeenDestroyed || a.Target.HasBeenDestroyed || a.TargetEffect == null || a.Actor.IsWildAnimal || a.Target.IsWildAnimal) return;
            LongTermRelationshipTypes now = Relationship.GetLongTermRelationship(a.Actor, a.Target);
            LTRData d = LTRData.Get(now);
            bool good = a.TargetEffect.ResultingResponsePositive;
            if (d == null || !TkmShows(now != start, good, d.IsPositive, !string.IsNullOrEmpty(d.Effect)) || !TkmTry("friendicon", kTkmIcon)) return;
            SocialComponent.SetSocialFeedbackForActorAndTarget(a.TargetEffect.LHS.STEffectCommodity, a.Actor, a.Target, good, 0, start, now);
            PatchCounters()[kTkmIcon + 1]++;
        }

        public class TkmIconHook
        {
            public void PlayedHook(Sim initiatingSim, Sim targetSim, string name, ActiveTopic topic, SocialRule bestEffect, LongTermRelationshipTypes previousLTR, LongTermRelationshipTypes currentLTR)
            {
                try
                {
                    if (sTkmStart.Count > 64) sTkmStart.Clear();  // socials that were reset in between
                    if (previousLTR == currentLTR) sTkmStart[(SocialInteractionA)(object)this] = previousLTR;  // else EA shows it now
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkmIcon + 2]++; }
                PlayedOrig(initiatingSim, targetSim, name, topic, bestEffect, previousLTR, currentLTR);
            }
            public void PlayedOrig(Sim initiatingSim, Sim targetSim, string name, ActiveTopic topic, SocialRule bestEffect, LongTermRelationshipTypes previousLTR, LongTermRelationshipTypes currentLTR) { }

            public void EffectHook()
            {
                EffectOrig();
                try
                {
                    SocialInteractionA a = (SocialInteractionA)(object)this;
                    LongTermRelationshipTypes start;
                    if (!sTkmStart.TryGetValue(a, out start)) return;
                    sTkmStart.Remove(a);
                    TkmIcon(a, start);
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkmIcon + 2]++; }
            }
            public void EffectOrig() { }
        }

        // ---- daylecture ----------------------------------------------------------------------------------------------------

        public class TkmLectureHook
        {
            public static void LectureHook(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i)
            {
                bool day = false;
                try { day = target != null && target.LotHome != null && !SimClock.IsTimeBetweenTimes(Sim.TeenBreakCurfewHour, Sim.TeenEndCurfewHour) && TkmTry("daylecture", kTkmLecture); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkmLecture + 2]++; }
                if (!day) { LectureOrig(actor, target, interaction, topic, i); return; }
                target.InteractionQueue.Add(GoInsideLot.Singleton.CreateInstance(target.LotHome, target, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true));  // the rest of EA's method
                PatchCounters()[kTkmLecture + 1]++;
            }
            public static void LectureOrig(Sim actor, Sim target, string interaction, ActiveTopic topic, InteractionInstance i) { }
        }

        // ---- badtalkreact --------------------------------------------------------------------------------------------------

        static Sim sTkmFeels;  // EA wants a reaction to a bad talk from this Sim now
        static readonly Dictionary<Sim, ReactionTypes> sTkmLater = new Dictionary<Sim, ReactionTypes>();  // insulted, the talk goes on

        static readonly FieldInfo sTkmLock = typeof(InteractionQueue).GetField("mIsHeadInteractionLocked", kTkmAll);

        // Does this order keep the reaction away? One of the player goes first. One with a higher priority (an NPC's work, going
        // home): EA's queue throws out everything of a lower priority that stands in front of it (RemoveLowerPriorityInteractions).
        internal static bool TkmFirst(bool behind, bool byPlayer, bool higher) { return behind && (byPlayer || higher); }

        // EA refuses it because the Sim still stands as in a talk; the talk is over, so it comes as his next action. Orders of the
        // player and more important ones that wait go first: then there is no reaction.
        static void TkmReactNow(Sim s, ReactionTypes type)
        {
            if (s.HasBeenDestroyed || !s.InWorld || s.IsSleeping || s.Conversation != null || !(s.Posture is Sim.SocializingPosture) || s.CurrentInteraction is IInteractionDoesntAllowReactions || !IdleManager.sReactionAnimations.ContainsKey(type)) return;
            InteractionPriority low = new InteractionPriority(InteractionPriorityLevel.Autonomous);
            bool locked = sTkmLock == null || (bool)sTkmLock.GetValue(s.InteractionQueue);  // else the reaction goes in front of the first order too
            foreach (InteractionInstance i in s.InteractionQueue.InteractionList)
                if (i != null && !i.Cancelled && TkmFirst(!locked || !s.InteractionQueue.IsRunning(i, true), i.GetInteractionParameters().UserDirected, i.GetPriority().CompareTo(low) > 0)) return;
            if (!TkmTry("badtalkreact", kTkmReact)) return;
            ReactionInteraction r = ReactionInteraction.Singleton.CreateInstance(s, s, low, true, true) as ReactionInteraction;
            r.SetReactionType(type);
            r.SetThoughtBalloon(string.Empty);
            r.SetThoughtBalloonAxis(ThoughtBalloonAxis.kNeutral);
            r.SetPosture(s.Posture);
            r.Hidden = true;
            r.SetTimeout(s.ReactionDefaultTimeout, SimClock.Add(SimClock.CurrentTime(), TimeUnit.Minutes, s.ReactionDefaultTimeout));
            s.InteractionQueue.CancelAllInteractionsByType(ReactionInteraction.Singleton);
            s.InteractionQueue.AddNext(r);
            TkmDone(s.InteractionQueue.HasInteraction(r), kTkmReact);
        }

        public class TkmPlayHook
        {
            public bool PlayHook(ReactionTypes reactionType, ReactionSpeed reactionSpeed)
            {
                bool r = PlayOrig(reactionType, reactionSpeed);
                Sim s = (Sim)(object)this;
                if (r || s != sTkmFeels) return r;
                try
                {
                    if (s.Conversation == null) TkmReactNow(s, reactionType);
                    else { if (sTkmLater.Count > 64) sTkmLater.Clear(); sTkmLater[s] = reactionType; }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkmReact + 2]++; }
                return r;
            }
            public bool PlayOrig(ReactionTypes reactionType, ReactionSpeed reactionSpeed) { return false; }
        }

        public class TkmCleanHook
        {
            public void CleanHook()
            {
                sTkmFeels = ((SocialInteractionA)(object)this).Target;
                try { CleanOrig(); }
                finally { sTkmFeels = null; }
            }
            public void CleanOrig() { }
        }

        public class TkmEndHook
        {
            public static void EndHook(Sim actor, ReactionSpeed speed)
            {
                sTkmFeels = actor;
                try { EndOrig(actor, speed); }
                finally { sTkmFeels = null; }
            }
            public static void EndOrig(Sim actor, ReactionSpeed speed) { }
        }

        public class TkmByeHook
        {
            public void ByeHook()
            {
                ByeOrig();
                if (sTkmLater.Count == 0) return;
                try
                {
                    SocialComponent c = (SocialComponent)(object)this;
                    Sim s = sTkmSim.GetValue(c) as Sim;
                    ReactionTypes type;
                    if (s == null || c.Conversation != null || !sTkmLater.TryGetValue(s, out type)) return;
                    sTkmLater.Remove(s);
                    if (!s.HasBeenDestroyed && !s.InteractionQueue.HasInteractionOfType(ReactionInteraction.Singleton)) TkmReactNow(s, type);  // else the end of the talk has one
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkmReact + 2]++; }
            }
            public void ByeOrig() { }
        }
    }
}
