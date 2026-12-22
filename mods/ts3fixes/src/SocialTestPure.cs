using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Social tests that only ask (docs/7004). Two switches, both ON by default. No tuning value changes. [verified, decompiled] each.
    //   socialtestpure   [59080-59082] five tests of a social call Relationship.Get(createIfNone: true), so only asking whether the social is
    //     possible makes two strangers know each other. For strangers the answer is given without making the relationship.
    //   mermaidtestfirst [59083-59085] two mermaid tests first search the whole world for the hidden island's marker and only then ask
    //     whether one of the two Sims is a mermaid. The cheap question comes first. Same answers.
    // 59086-59099 spare. Counters: would / fixed / errors.
    public static partial class Fixes
    {
        const int kStpPure = 59080, kStpFirst = 59083;

        static bool StpAct(string sw, int would)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? would + 1 : would]++;
            return on;
        }

        // Pure: EA would make a new relationship now (it refuses a Sim with itself and invalid descriptions).
        internal static bool StpNew(bool valid, bool same, bool known) { return valid && !same && !known; }

        // True: strangers, and the caller answers for them.
        static bool StpStrangers(Sim a, Sim b)
        {
            try
            {
                if (a == null || b == null || a.SimDescription == null || b.SimDescription == null) return false;
                return StpNew(a.SimDescription.IsValidDescription && b.SimDescription.IsValidDescription, a.SimDescription == b.SimDescription, Relationship.Get(a, b, false) != null)
                    && StpAct("socialtestpure", kStpPure);
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kStpPure + 2]++; return false; }
        }

        static void ApplySocialTestPure()
        {
            Type[] args = { typeof(Sim), typeof(Sim), typeof(ActiveTopic), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() };
            if (ShortcutOn("socialtestpure"))
            {
                Patch(typeof(SocialTest), "IsTargetSelectableWithPartnerAndNotRomanticInterestOfActor", args, typeof(StpPartnerHook), "TestHook", "TestOrig");
                Patch(typeof(SocialTest), "TestInkBlot", args, typeof(StpInkHook), "TestHook", "TestOrig");
                Patch(typeof(SocialTest), "SimsAreNotEnemies", args, typeof(StpEnemyHook), "TestHook", "TestOrig");
                Patch(typeof(SocialTest), "TestPoisonKiss", args, typeof(StpKissHook), "TestHook", "TestOrig");
            }
            if (ShortcutOn("socialtestpure") || ShortcutOn("mermaidtestfirst"))
                Patch(typeof(SocialTest), "MermaidShowHiddenIslandProcCommonTest", args, typeof(StpShowHook), "TestHook", "TestOrig");
            if (ShortcutOn("mermaidtestfirst"))
                Patch(typeof(SocialTest), "MermaidLandBeAskedAboutSecretSocialProcTest", args, typeof(StpLandHook), "TestHook", "TestOrig");
        }

        public class StpPartnerHook
        {
            // A new relationship is not romantic, so EA says yes when its other tests pass.
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                if (!actor.IsSelectable && target.IsSelectable && target.Partner != null && target.Partner != actor.SimDescription && StpStrangers(actor, target)) return true;
                return TestOrig(actor, target, topic, isAutonomous, ref cb);
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class StpInkHook
        {
            // Strangers are no enemies.
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                if (actor.SkillManager.HasElement(Sims3.Gameplay.Skills.SkillNames.Science) && StpStrangers(actor, target)) return true;
                return TestOrig(actor, target, topic, isAutonomous, ref cb);
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class StpEnemyHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                return StpStrangers(actor, target) || TestOrig(actor, target, topic, isAutonomous, ref cb);
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class StpKissHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                if (actor.SimDescription.IsPlantSim && StpStrangers(actor, target)) return false;
                return TestOrig(actor, target, topic, isAutonomous, ref cb);
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class StpShowHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                Sim merm = null, other = null;
                if (!OccultMermaid.WhosTheSelectableSimAndWhosMerm(actor, target, ref merm, ref other))
                {
                    if (StpAct("mermaidtestfirst", kStpFirst)) return false;
                }
                else if (StpStrangers(other, merm)) return false;  // she shows the way only to a Sim she likes
                return TestOrig(actor, target, topic, isAutonomous, ref cb);
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }

        public class StpLandHook
        {
            public static bool TestHook(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb)
            {
                if (!SocialTest.MermaidSocialProcTest(actor, target, topic, isAutonomous, ref cb) && StpAct("mermaidtestfirst", kStpFirst)) return false;
                return TestOrig(actor, target, topic, isAutonomous, ref cb);
            }
            public static bool TestOrig(Sim actor, Sim target, ActiveTopic topic, bool isAutonomous, ref GreyedOutTooltipCallback cb) { return false; }
        }
    }
}
