using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Harness check of ActionTopic.cs (docs/12596). force: a housemate has "just" done each of six actions (the note EA's Sim.LoopSim makes); which topic the game's own
    // SimActiveTopics then finds and which talk its list offers a Sim on its own. Then the talk about fishing is ordered. result: how it ended.
    public static partial class Fixes
    {
        static InteractionInstance sAtpRun;
        static string sAtpAlone;

        public static object ActiontopicCheck(string what)
        {
            string line;
            try { line = what == "result" ? AtpResult() : what == "force" ? AtpForce() : "actiontopic <force|result>"; }
            catch (Exception ex) { line = "actiontopic " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string AtpSw() { return ShortcutOn("actiontopic") ? "on" : "off"; }

        static string AtpResult()
        {
            int[] c = PatchCounters();
            string end = "";
            Sim a = PlumbBob.SelectedActor;
            if (sAtpRun != null && a != null)
            {
                bool queued = false;
                foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i == sAtpRun) queued = true;
                SocialInteractionA run = sAtpRun as SocialInteractionA;
                end = ", alone " + sAtpAlone + ", talk: " + (queued ? "still in the queue" : "over") + ", taken as " + (run == null || run.TargetEffect == null ? "nothing" : run.TargetEffect.RHS.STEffectCommodity.ToString());
            }
            return "actiontopic result (switch " + AtpSw() + "): given " + c[kAtpSlot] + ", not found " + c[kAtpSlot + 1] + ", errors " + (kAtpSlot + 2) + "=" + c[kAtpSlot + 2] + end;
        }

        // what the game offers a Sim on its own after the other one did this: "topic > talk"
        static string AtpAsk(Sim a, Sim other, string interaction, string obj)
        {
            InteractionTuning t = AutonomyTuning.GetTuning(interaction, obj);
            if (t == null) return "no tuning";
            SocialComponent sc = other.SocialComponent;
            sc.SetLastInteractionToTalkAbout(null);
            if (!string.IsNullOrEmpty(t.ActionTopic))  // EA's own test in Sim.LoopSim
            {
                sc.LastInteractionToTalkAboutTuning = t;
                sc.LastInteractionFinishedWhen = SimClock.CurrentTime();
            }
            FieldInfo f = typeof(SocialComponent).GetField("mActiveTopics", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            SimActiveTopics topics = f == null ? null : f.GetValue(a.SocialComponent) as SimActiveTopics;
            MethodInfo m = typeof(SimActiveTopics).GetMethod("BuildUpSortedTopics", BindingFlags.Instance | BindingFlags.NonPublic);
            if (topics == null || m == null) return "no way in";
            List<ActiveTopic> found = m.Invoke(topics, new object[] { other.SimDescription, null, false }) as List<ActiveTopic>;
            string r = "";
            foreach (ActiveTopic topic in found)
            {
                if (!topic.Type.StartsWith("Action ")) continue;
                r += topic.Type.Substring(7);
                foreach (SocialInteractionCandidate c in ActionAvailabilityData.Get(a, other, topic.Type, LongTermRelationshipTypes.Default, false, topic, true)) r += " > " + c.Name;
            }
            sc.SetLastInteractionToTalkAbout(null);
            return r.Length == 0 ? "-" : r;
        }

        static string AtpForce()
        {
            ActionTopicSync();
            string head = "actiontopic force (switch " + AtpSw() + "): ";
            sAtpRun = null;
            Sim a = PlumbBob.SelectedActor, other = null;
            if (a == null) return head + "no selected Sim; verdict: UNKNOWN";
            foreach (Sim s in a.Household.Sims) if (s != a && s.IsHuman && s.SimDescription.TeenOrAbove) { other = s; break; }
            if (other == null) return head + "no housemate; verdict: UNKNOWN";
            a.TraitManager.RemoveAllElements();
            other.TraitManager.RemoveAllElements();
            const string g = "Sims3.Gameplay.", h = "Sims3.Gameplay.Objects.HobbiesSkills.";
            string own = AtpAsk(a, other, h + "Guitar+Play+Definition", h + "Guitar");
            string fish = AtpAsk(a, other, g + "Objects.Fishing.FishHere+Definition", g + "Core.Terrain");
            string drums = AtpAsk(a, other, h + "Drums+Play+Definition", h + "Drums");
            string pool = AtpAsk(a, other, h + "PoolTable+PlayPool+Definition", h + "PoolTable");
            string tub = AtpAsk(a, other, g + "Objects.Plumbing.HotTubBase+RepairHotTub+Definition", g + "Objects.Plumbing.HotTubBase");
            string theft = AtpAsk(a, other, g + "Services.BurglarSituation+Stealing+Steal+Definition", g + "Abstracts.GameObject");
            bool fixd = fish == "Fish > AskAboutFish" && drums == "Music > Compliment Music" && pool == "Game > Ask About Game" && tub == "Repair > Compliment Handiness" && theft == "Antisocial > Ask About Antisocial Action";
            bool broken = fish == "-" && drums == "-" && pool == "-" && tub == "-" && theft == "Read Newspaper > Ask About News";
            if (fixd)
            {
                // as EA's scripts start a talk; the test's own answer for a Sim doing it alone is only reported
                InteractionInstanceParameters alone = new InteractionInstanceParameters(new InteractionObjectPair(new SocialInteractionA.Definition("AskAboutFish", new string[0], null, false), other), a, new InteractionPriority(InteractionPriorityLevel.Autonomous), true, true);
                GreyedOutTooltipCallback why = null;
                sAtpAlone = new SocialInteractionA.Definition("AskAboutFish", new string[0], null, false).Test(ref alone, ref why).ToString();
                sAtpRun = new SocialInteractionA.Definition("AskAboutFish", new string[0], null, false).CreateInstance(other, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                a.InteractionQueue.Add(sAtpRun);
            }
            return head + "guitar (EA's own) " + own + "; fishing " + fish + "; drums " + drums + "; pool " + pool + "; hot tub repair " + tub + "; burglary " + theft + "; verdict: " + (own != "Music > Compliment Music" ? "UNKNOWN" : fixd ? "FIXED" : broken ? "BROKEN" : "WRONG");
        }
    }
}
