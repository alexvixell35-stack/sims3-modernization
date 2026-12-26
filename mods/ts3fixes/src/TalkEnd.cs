using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using System.Collections.Generic;
using System.Reflection;
using System;

namespace Ts3Fixes
{
    // How a talk ends and goes on (docs/12534). Three switches, all ON, read per call. No tuning value changes, nothing saved.
    // [verified, decompiled]
    // leftbadtalk: Conversation.RemoveSim halves the mood of the talk (turning a weak one into Friendly) before it asks whether
    // the Sim who is left standing had a bad talk; the one who walks off is asked before that. Both are asked the same now.
    // dramaticslap: a Dramatic Sim slaps after every social that was MEANT as an insult, even when he took it well. The Diva
    // line right below it in EA's code asks for the result too.
    // mergetopics: Conversation.Merge drops the list of topic socials that are used up, which free will and the menu both read.
    public static partial class Fixes
    {
        const int kTkeLeft = 120459, kTkeSlap = 120463, kTkeTopics = 120466;  // would (both arms) / fixed / errors; 120462: reactions asked for

        static readonly FieldInfo sTkeUsed = typeof(Conversation).GetField("mTopicalSocialsAlreadyUsed", kInstAll);
        static readonly List<Sim> sTkeWaits = new List<Sim>();  // left standing after a bad talk, EA has not asked for the reaction yet
        static Sim sTkeSlapper, sTkeSlapped;  // a Dramatic Sim who took this Sim's insult well

        static void ApplyTalkEnd()
        {
            Patch(typeof(Conversation), "RemoveSim", new Type[] { typeof(Sim) }, typeof(TkeLeftHook), "RemoveHook", "RemoveOrig");
            Patch(typeof(TraitFunctions), "TraitReactionToFinishingConversationNegatively", new Type[] { typeof(Sim), typeof(ReactionSpeed) }, typeof(TkeAskHook), "AskHook", "AskOrig");
            Patch(typeof(Conversation), "UpdateSimAfterInteraction", new Type[] { typeof(Sim), typeof(Sim), typeof(SocialRule) }, typeof(TkeSlapHook), "AfterHook", "AfterOrig");
            Patch(typeof(InteractionQueue), "PushAsContinuation", new Type[] { typeof(InteractionInstance), typeof(InteractionInstance), typeof(bool), typeof(bool) }, typeof(TkePushHook), "PushHook", "PushOrig");
            if (sTkeUsed == null) AppliedLog().Add("mergetopics: not found: Conversation.mTopicalSocialsAlreadyUsed");
            else Patch(typeof(Conversation), "Merge", new Type[] { typeof(Conversation), typeof(Conversation) }, typeof(TkeMergeHook), "MergeHook", "MergeOrig");
        }

        // ---- leftbadtalk ---------------------------------------------------------------------------------------------------

        // The one left standing when this Sim leaves a talk of two that went wrong, else null.
        static Sim TkeLeftAfterBadTalk(Conversation talk, Sim leaves)
        {
            Sim last = TkmLast(new List<Sim>(talk.Members), leaves);
            if (last == null || last.HasBeenDestroyed || leaves.SimDescription == null || last.SimDescription == null) return null;
            Relationship r = Relationship.Get(leaves, last, false);
            return r != null && r.STC != null && r.STC.InNegativeContext ? last : null;
        }

        public class TkeLeftHook
        {
            public void RemoveHook(Sim sim)
            {
                Sim last = null;
                try { last = TkeLeftAfterBadTalk((Conversation)(object)this, sim); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkeLeft + 2]++; }
                if (last == null) { RemoveOrig(sim); return; }
                bool missed;
                sTkeWaits.Add(last);
                try { RemoveOrig(sim); }
                finally { missed = sTkeWaits.Remove(last); }
                // a new talk may have begun meanwhile: EA's method can wait for an animation
                if (!missed || last.HasBeenDestroyed || last.Conversation != null) return;
                PatchCounters()[kTkeLeft]++;
                if (!ShortcutOn("leftbadtalk")) return;
                try
                {
                    TraitFunctions.TraitReactionToFinishingConversationNegatively(last, ReactionSpeed.AfterInteraction);
                    PatchCounters()[kTkeLeft + 1]++;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkeLeft + 2]++; }
            }
            public void RemoveOrig(Sim sim) { }
        }

        public class TkeAskHook
        {
            public static void AskHook(Sim actor, ReactionSpeed speed)
            {
                PatchCounters()[kTkeLeft + 3]++;
                sTkeWaits.Remove(actor);
                AskOrig(actor, speed);
            }
            public static void AskOrig(Sim actor, ReactionSpeed speed) { }
        }

        // ---- dramaticslap --------------------------------------------------------------------------------------------------

        // Meant as an insult, taken well: EA's test of the Diva line.
        static bool TkeTakenWell(SocialRule rule)
        {
            return rule != null && rule.LHS != null && rule.RHS != null && rule.LHS.IntendedCommodity == CommodityTypes.Insulting && CommodityData.IsPositive(rule.RHS.STEffectCommodity);
        }

        public class TkeSlapHook
        {
            public static void AfterHook(Sim sim, Sim targetSim, SocialRule bestEffect)
            {
                bool well = false;
                try { well = sim != null && targetSim != null && targetSim.HasTrait(TraitNames.Dramatic) && TkeTakenWell(bestEffect); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkeSlap + 2]++; }
                if (!well) { AfterOrig(sim, targetSim, bestEffect); return; }
                sTkeSlapper = targetSim; sTkeSlapped = sim;
                try { AfterOrig(sim, targetSim, bestEffect); }
                finally { sTkeSlapper = null; sTkeSlapped = null; }
            }
            public static void AfterOrig(Sim sim, Sim targetSim, SocialRule bestEffect) { }
        }

        // The slap is held back before it is queued: once in the queue it throws out what the Sim chose himself.
        public class TkePushHook
        {
            public bool PushHook(InteractionInstance triggeringInteraction, InteractionInstance instance, bool mustRun, bool assertOnFail)
            {
                if (sTkeSlapper != null && instance != null && instance.InstanceActor == sTkeSlapper && instance.Target == sTkeSlapped)
                {
                    SocialInteractionA.Definition d = instance.InteractionDefinition as SocialInteractionA.Definition;
                    if (d != null && d.ActionKey == "Slap")
                    {
                        PatchCounters()[kTkeSlap]++;
                        if (ShortcutOn("dramaticslap")) { PatchCounters()[kTkeSlap + 1]++; return false; }
                    }
                }
                return PushOrig(triggeringInteraction, instance, mustRun, assertOnFail);
            }
            public bool PushOrig(InteractionInstance triggeringInteraction, InteractionInstance instance, bool mustRun, bool assertOnFail) { return false; }
        }

        // ---- mergetopics ---------------------------------------------------------------------------------------------------

        static void TkeCarry(Conversation old, Conversation merged)
        {
            Dictionary<Sim, Dictionary<string, bool>> from = (Dictionary<Sim, Dictionary<string, bool>>)sTkeUsed.GetValue(old), to = (Dictionary<Sim, Dictionary<string, bool>>)sTkeUsed.GetValue(merged);
            foreach (KeyValuePair<Sim, Dictionary<string, bool>> used in from)
            {
                if (to.ContainsKey(used.Key) || !merged.ContainsSim(used.Key)) continue;
                PatchCounters()[kTkeTopics]++;
                if (!ShortcutOn("mergetopics")) continue;
                to[used.Key] = new Dictionary<string, bool>(used.Value);
                PatchCounters()[kTkeTopics + 1]++;
            }
        }

        public class TkeMergeHook
        {
            public static Conversation MergeHook(Conversation c1, Conversation c2)
            {
                Conversation merged = MergeOrig(c1, c2);
                try
                {
                    if (merged != null && merged != c1 && merged != c2) { TkeCarry(c1, merged); TkeCarry(c2, merged); }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kTkeTopics + 2]++; }
                return merged;
            }
            public static Conversation MergeOrig(Conversation c1, Conversation c2) { return null; }
        }

        // reflect_call Ts3Fixes.Fixes.TalkEndCheck: "run" = the hooks are in, a switch name = its counters.
        public static object TalkEndCheck(string what)
        {
            int at = what == "leftbadtalk" ? kTkeLeft : what == "dramaticslap" ? kTkeSlap : what == "mergetopics" ? kTkeTopics : 0;
            if (at != 0)
            {
                int[] c = PatchCounters();
                string line = what + " result (switch " + (ShortcutOn(what) ? "on" : "off") + "): would " + at + "=" + c[at] + ", fixed " + (at + 1) + "=" + c[at + 1] + ", errors " + (at + 2) + "=" + c[at + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "talkend <run|leftbadtalk|dramaticslap|mergetopics>";
            int hooks = EpSwapCount(typeof(TkeLeftHook)) + EpSwapCount(typeof(TkeAskHook)) + EpSwapCount(typeof(TkeSlapHook)) + EpSwapCount(typeof(TkePushHook)) + EpSwapCount(typeof(TkeMergeHook));
            return "talkend check: hooks " + hooks + " of 5; verdict: " + (hooks == 5 ? "OK" : "UNEXPECTED");
        }
    }
}
