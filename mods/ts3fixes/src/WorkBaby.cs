using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Two talks EA prepared but never offers (docs/12460). Each has its own switch, both ON.
    //
    //   begjobback    [120121-120123] "Beg For Job Back" hangs on EA's topic "Quit Work", which only quitting face to face raises. A Sim with EA's Fired moodlet now has that topic
    //                 with the boss of the job he left last. Only in the player's menu.
    //   babycongrats  [120124-120126] EA's topic "Recently Had Baby" has no social. Others can now say EA's plain "Congratulate" (from the wedding) about it.
    // Counters each: found while off / offered / errors.
    // One hook, behind EA's list of socials for the topics of a talk. EA's own list is kept as it is, ours is added at the end. Nothing is stored: the added topic lives in the offered
    // social, like EA's in the talk. EA's loaded data stays untouched.
    public static partial class Fixes
    {
        const int kWkbBeg = 120121, kWkbBaby = 120124;
        const string kWkbQuitTopic = "Quit Work", kWkbBabyTopic = "Recently Had Baby", kWkbCongratulate = "Wedding Congratulations";

        delegate bool WkbAllowedFn(Sim actor, Sim target, CommodityTypes mood);
        static WkbAllowedFn sWkbAllowed;  // EA's SocialComponent.IsIntendedCommodityAllowedForSocial (internal)

        static void ApplyWorkBaby()
        {
            MethodInfo allowed = typeof(SocialComponent).GetMethod("IsIntendedCommodityAllowedForSocial", kStaticAll, null, new Type[] { typeof(Sim), typeof(Sim), typeof(CommodityTypes) }, null);
            if (allowed == null) { DiagLine("begjobback, babycongrats: not installed, EA's mood test was not found"); return; }
            sWkbAllowed = (WkbAllowedFn)Bind(typeof(WkbAllowedFn), null, allowed);
            Patch(typeof(Conversation), "GetActiveTopicInteractions", new Type[] { typeof(LongTermRelationshipTypes), typeof(Sim), typeof(Sim), typeof(Conversation), typeof(bool), typeof(List<SocialInteractionCandidate>) },
                typeof(WorkBabyHook), "WkbHook", "WkbOrig");
        }

        static bool WkbHas(List<SocialInteractionCandidate> list, string social)
        {
            if (list != null) foreach (SocialInteractionCandidate c in list) if (c.Name == social) return true;
            return false;
        }

        // The last step of EA's method: the mood must be allowed between the two, and no social is listed twice.
        static bool WkbAdd(List<SocialInteractionCandidate> list, List<SocialInteractionCandidate> others, SocialInteractionCandidate c, Sim actor, Sim target, string sw, int slot)
        {
            ActionData data = ActionData.Get(c.Name);
            if (data == null || WkbHas(list, c.Name) || WkbHas(others, c.Name) || !sWkbAllowed(actor, target, data.IntendedCommodityString)) return false;
            int[] n = PatchCounters();
            if (!ShortcutOn(sw)) { n[slot]++; return false; }
            list.Add(c);
            n[slot + 1]++;
            return true;
        }

        // The job left last: the Fired moodlet does not say which job it was.
        static Occupation WkbLastJob(CareerManager m)
        {
            Occupation last = null;
            foreach (Occupation o in m.QuitCareers.Values)
                if (o != null && (last == null || o.mDateLeftOccupation.Ticks > last.mDateLeftOccupation.Ticks)) last = o;
            return last;
        }

        static void WkbBeg(List<SocialInteractionCandidate> list, List<SocialInteractionCandidate> others, LongTermRelationshipTypes group, Sim actor, Sim target)
        {
            if (actor.BuffManager == null || !actor.BuffManager.HasElement(BuffNames.Fired)) return;
            CareerManager m = actor.CareerManager;
            if (m == null || m.Occupation != null || m.RetiredCareer != null || m.QuitCareers == null) return;  // a new job or a pension: nothing to beg for
            Occupation job = WkbLastJob(m);
            if (job == null || job.Boss == null || job.Boss != target.SimDescription) return;
            ActiveTopic topic = new ActiveTopic(kWkbQuitTopic, actor.SimDescription, actor.SimDescription);
            foreach (SocialInteractionCandidate c in topic.GetInteractions(actor, target, group, false))  // with EA's own test: he is still boss there
                WkbAdd(list, others, c, actor, target, "begjobback", kWkbBeg);
        }

        static void WkbCongratulate(List<SocialInteractionCandidate> list, List<SocialInteractionCandidate> others, Sim actor, Sim target, bool isAutonomous)
        {
            if (!actor.IsHuman || !target.IsHuman || target.SocialComponent == null) return;
            ActiveTopic topic = target.SocialComponent.GetActiveTopic(kWkbBabyTopic);
            if (topic == null || topic.Active != target.SimDescription || !topic.PassesTestFunction()) return;  // EA's 24 hours
            // By free will not from Sims who dislike children, nor from mean ones (as in EA's "Birthday Congratulations").
            if (isAutonomous && (actor.HasTrait(TraitNames.DislikesChildren) || actor.HasTrait(TraitNames.MeanSpirited))) return;
            ActionData data = ActionData.Get(kWkbCongratulate);
            if (data == null) return;
            GreyedOutTooltipCallback why = null;
            if (!IUtil.IsPass(data.Test(actor, target, isAutonomous, topic, ref why))) return;  // EA's own test leaves out the partner
            WkbAdd(list, others, new SocialInteractionCandidate(kWkbCongratulate, data.GetParentMenu(actor, target), topic), actor, target, "babycongrats", kWkbBaby);
        }

        public class WorkBabyHook
        {
            public static List<SocialInteractionCandidate> WkbHook(LongTermRelationshipTypes group, Sim actor, Sim target, Conversation c, bool isAutonomous, List<SocialInteractionCandidate> otherInteractions)
            {
                List<SocialInteractionCandidate> list = WkbOrig(group, actor, target, c, isAutonomous, otherInteractions);  // EA's exceptions pass through as in EA
                if (list == null || actor == null || target == null) return list;
                if (!isAutonomous)
                {
                    try { WkbBeg(list, otherInteractions, group, actor, target); }
                    catch (Exception e) { if (PatchCounters()[kWkbBeg + 2]++ == 0) DiagLine("begjobback: error " + e.GetType().Name + ": " + e.Message); }
                }
                try { WkbCongratulate(list, otherInteractions, actor, target, isAutonomous); }
                catch (Exception e) { if (PatchCounters()[kWkbBaby + 2]++ == 0) DiagLine("babycongrats: error " + e.GetType().Name + ": " + e.Message); }
                return list;
            }
            public static List<SocialInteractionCandidate> WkbOrig(LongTermRelationshipTypes group, Sim actor, Sim target, Conversation c, bool isAutonomous, List<SocialInteractionCandidate> otherInteractions) { return null; } // receives EA's GetActiveTopicInteractions
        }

        // Harness: the counter line of one switch, also written to ts3native.log.
        public static object WorkBabyCheck(string sw)
        {
            int slot = sw == "begjobback" ? kWkbBeg : sw == "babycongrats" ? kWkbBaby : 0;
            if (slot == 0) return "WorkBabyCheck <begjobback|babycongrats>";
            int[] c = PatchCounters();
            string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + slot + "=" + c[slot] + ", fixed " + (slot + 1) + "=" + c[slot + 1] + ", errors " + (slot + 2) + "=" + c[slot + 2];
            DiagLine(line);
            return line;
        }
    }
}
