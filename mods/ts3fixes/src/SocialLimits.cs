using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Situations;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Two limits for socials that are a choice, both OFF by default (docs/10203). No tuning value changes. [verified, decompiled].
    // Counters are would / fixed / errors.
    //
    //   parentfight  [89090-89092] fights, bar brawls and slaps between parent and child are refused in both directions
    //   cancelnopay  [89093-89095] a sale, a tune-up or a break-up the player cancels does not go through
    public static partial class Fixes
    {
        const int kSlmParent = 89090, kSlmCancel = 89093;

        const BindingFlags kSlmAll = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        // For a change that can fail: counts only "would" (switch off). SlmDone counts fixed, or an error when the changed state
        // read back is not there.
        static bool SlmTry(string sw, int would)
        {
            if (ShortcutOn(sw)) return true;
            PatchCounters()[would]++;
            return false;
        }

        static void SlmDone(bool there, int would) { PatchCounters()[there ? would + 1 : would + 2]++; }

        static bool SlmHave(string sw, object m, string name)
        {
            if (m != null) return true;
            AppliedLog().Add(sw + ": not found: " + name);
            return false;
        }
        static readonly FieldInfo sSlmEffect = typeof(SocialInteractionA).GetField("mTargetEffect", kSlmAll), sSlmAdd = typeof(SocialRuleRHS).GetField("mInteractionBitsAdded", kSlmAll),
            sSlmRemove = typeof(SocialRuleRHS).GetField("mInteractionBitsRemoved", kSlmAll), sSlmAfter = typeof(SocialRuleRHS).GetField("mProceduralEffectAfterUpdate", kSlmAll);
        static readonly MethodInfo sSlmCopy = typeof(object).GetMethod("MemberwiseClone", kSlmAll);

        static void ApplySocialLimits()
        {
            if (ShortcutOn("parentfight"))
            {
                Type[] test = new Type[] { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
                Patch(typeof(SocialTest), "TestFight", test, typeof(SlmFightHook), "TestHook", "TestOrig");
                Patch(typeof(SocialTest), "TestBarBrawl", test, typeof(SlmBrawlHook), "TestHook", "TestOrig");
                Patch(typeof(SocialTest), "TestSlap", test, typeof(SlmSlapHook), "TestHook", "TestOrig");
                Patch(typeof(SocialTest), "TestDivaSlap", test, typeof(SlmDivaHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("cancelnopay") && SlmHave("cancelnopay", sSlmEffect, "SocialInteractionA.mTargetEffect") && SlmHave("cancelnopay", sSlmAdd, "SocialRuleRHS.mInteractionBitsAdded")
                && SlmHave("cancelnopay", sSlmRemove, "SocialRuleRHS.mInteractionBitsRemoved") && SlmHave("cancelnopay", sSlmAfter, "SocialRuleRHS.mProceduralEffectAfterUpdate") && SlmHave("cancelnopay", sSlmCopy, "Object.MemberwiseClone"))
                Patch(typeof(SocialInteractionA), "PostSocialLoop", Type.EmptyTypes, typeof(SlmLoopHook), "LoopHook", "LoopOrig");
        }

        // ---- pure rules (also used by the check) -------------------------------------------------------------------------

        // The short list: money changes hands, or a couple is over.
        internal static bool SlmForGood(string social)
        {
            switch (social)
            {
                case "Break Up":
                case "Divorce":
                case "Cancel Wedding":
                case "Ask to Break up With":
                case "Tune Up":
                case "Pro Tune Up":
                case "Sell Album":
                case "Sell Remix Album":
                case "Sell Test Answers": return true;
            }
            return false;
        }

        internal static bool SlmRefuse(bool allowed, bool parentAndChild, bool blindRage) { return allowed && parentAndChild && !blindRage; }

        // ---- parentfight -------------------------------------------------------------------------------------------------

        // EA lets these through before it asks who is whose parent.
        static bool SlmRage(Sim s)
        {
            if (s.BuffManager.HasElement(BuffNames.FistsofFury)) return true;
            if (s.Autonomy == null || s.Autonomy.SituationComponent == null || s.Autonomy.SituationComponent.Situations == null) return false;
            foreach (Situation t in s.Autonomy.SituationComponent.Situations)
            {
                ImprovedProtestSituation p = t as ImprovedProtestSituation;
                if (p != null && p.Child is ImprovedProtestSituation.Riot) return true;
            }
            return false;
        }

        static bool SlmTest(bool allowed, Sim a, Sim b, bool fight)
        {
            try
            {
                if (!allowed || a == null || b == null || a.Genealogy == null || b.Genealogy == null) return allowed;
                bool family = a.Genealogy.IsParentOrStepParent(b.Genealogy) || b.Genealogy.IsParentOrStepParent(a.Genealogy);
                if (!SlmRefuse(allowed, family, family && fight && SlmRage(a)) || !SlmTry("parentfight", kSlmParent)) return allowed;
                PatchCounters()[kSlmParent + 1]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSlmParent + 2]++; }
            return allowed;
        }

        public class SlmFightHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return SlmTest(TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback), actor, target, true); }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class SlmBrawlHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return SlmTest(TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback), actor, target, false); }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class SlmSlapHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return SlmTest(TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback), actor, target, false); }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        public class SlmDivaHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return SlmTest(TestOrig(actor, target, topic, isAutonomous, ref greyedOutTooltipCallback), actor, target, false); }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; }
        }

        // ---- cancelnopay -------------------------------------------------------------------------------------------------

        static void SlmCancelled(SocialInteractionA a)
        {
            try
            {
                SocialInteractionA.Definition d = a.InteractionDefinition as SocialInteractionA.Definition;
                SocialRule rule = a.TargetEffect;
                if (d == null || rule == null || rule.RHS == null || !SlmForGood(d.ActionKey) || !a.Actor.HasExitReason(ExitReason.UserCanceled) && !a.Target.HasExitReason(ExitReason.UserCanceled) || !SlmTry("cancelnopay", kSlmCancel)) return;
                // a copy for this one social, without the step after it and without the marks of a break-up; liking, stances and
                // clean-up read the rest of it and are as before
                SocialRuleRHS none = (SocialRuleRHS)sSlmCopy.Invoke(rule.RHS, null);
                sSlmAfter.SetValue(none, null);
                sSlmAdd.SetValue(none, LongTermRelationship.InteractionBits.None);
                sSlmRemove.SetValue(none, LongTermRelationship.InteractionBits.None);
                SocialRule mine = new SocialRule(rule.LHS, none);
                mine.ResultingResponsePositive = rule.ResultingResponsePositive;
                sSlmEffect.SetValue(a, mine);
                if (d.ActionKey == "Tune Up" || d.ActionKey == "Pro Tune Up") a.Actor.SkillManager.StopSkillGain(SkillNames.BotBuilding);  // the skipped step would have done that
                SlmDone(a.TargetEffect.RHS.ProceduralEffectAfterUpdate == null, kSlmCancel);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSlmCancel + 2]++; }
        }

        public class SlmLoopHook
        {
            public void LoopHook()  // right after the last loop, before EA hands out the results
            {
                LoopOrig();
                SlmCancelled((SocialInteractionA)(object)this);
            }
            public void LoopOrig() { }
        }
    }
}
