using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.UI.Controller;

namespace Ts3Fixes
{
    // Harness check of LostTalks.cs (docs/12595). force: the lists the game itself gives for a talk about cooking with a Sim of another household who can cook, and for
    // an impolite talk; when offered, EA's recipe callback runs and "Dismiss Rudely" is ordered on a housemate. result: what became of the order.
    public static partial class Fixes
    {
        static InteractionInstance sLtRun;

        public static object LosttalksCheck(string what)
        {
            string line;
            try { line = what == "result" ? LtResult() : what == "force" ? LtForce() : "losttalks <force|result>"; }
            catch (Exception ex) { line = "losttalks " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string LtSw() { return ShortcutOn("askrecipe") && ShortcutOn("dismissrude") ? "on" : ShortcutOn("askrecipe") || ShortcutOn("dismissrude") ? "mixed" : "off"; }

        static string LtResult()
        {
            int[] c = PatchCounters();
            string end = "";
            Sim a = PlumbBob.SelectedActor;
            if (sLtRun != null && a != null)
            {
                bool queued = false;
                foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i == sLtRun) queued = true;
                SocialInteractionA run = sLtRun as SocialInteractionA;
                end = ", ordered: " + (queued ? "still in the queue" : "over") + ", taken as " + (run == null || run.TargetEffect == null ? "nothing" : run.TargetEffect.RHS.STEffectCommodity.ToString());
            }
            return "losttalks result (switches " + LtSw() + "): lists recipe " + c[kLtSlot] + ", rude " + c[kLtSlot + 1] + ", errors " + (kLtSlot + 2) + "=" + c[kLtSlot + 2] + end;
        }

        static int LtOffers(List<SocialInteractionCandidate> list, string talk)
        {
            int n = 0;
            foreach (SocialInteractionCandidate c in list) if (c.Name == talk) n++;
            return n;
        }

        static string LtForce()
        {
            LostTalksSync();
            string head = "losttalks force (switches " + LtSw() + "): ";
            sLtRun = null;
            Sim a = PlumbBob.SelectedActor, mate = null, cook = null;
            if (a == null) return head + "no selected Sim; verdict: UNKNOWN";
            a.TraitManager.RemoveAllElements();
            foreach (Sim s in a.Household.Sims) if (s != a && s.IsHuman && s.SimDescription.TeenOrAbove) { mate = s; break; }
            foreach (Sim s in LotManager.Actors) if (s.IsHuman && s.SimDescription.YoungAdultOrAbove && s.Household != a.Household && s.Service == null && !s.SimDescription.HasActiveRole) { cook = s; break; }
            if (mate == null || cook == null) return head + "a Sim is missing; verdict: UNKNOWN";
            Cooking mine = a.SkillManager.AddElement(SkillNames.Cooking) as Cooking;
            Cooking theirs = cook.SkillManager.AddElement(SkillNames.Cooking) as Cooking;
            if (mine == null || theirs == null) return head + "no Cooking skill; verdict: UNKNOWN";
            while (mine.SkillLevel < 3) mine.ForceSkillLevelUp(mine.SkillLevel + 1);
            int recipe = LtOffers(ActionAvailabilityData.Get(a, cook, "Cooking", LongTermRelationshipTypes.Default, true, null, false), sLtTalk[0]);
            int home = LtOffers(ActionAvailabilityData.Get(a, mate, "Cooking", LongTermRelationshipTypes.Default, true, null, false), sLtTalk[0]);
            int alone = LtOffers(ActionAvailabilityData.Get(a, cook, "Cooking", LongTermRelationshipTypes.Default, true, null, true), sLtTalk[0]);
            int rude = LtOffers(ActionAvailabilityData.Get(a, mate, ShortTermContextTypes.Impolite, LongTermRelationshipTypes.Default, true, null, false), sLtTalk[1]);
            a.TraitManager.AddElement(TraitNames.Good);
            bool good = a.TraitManager.HasElement(TraitNames.Good);
            int kind = LtOffers(ActionAvailabilityData.Get(a, mate, ShortTermContextTypes.Impolite, LongTermRelationshipTypes.Default, true, null, false), sLtTalk[1]);
            a.TraitManager.RemoveElement(TraitNames.Good);
            string none = null; bool local = false;
            string text = ActionData.Get(sLtTalk[0]).GetName(a, cook, null, ref none, ref local) + "', '" + ActionData.Get(sLtTalk[1]).GetName(a, mate, null, ref none, ref local);
            int learned = 0;
            if (recipe > 0)
            {
                int before = mine.KnownRecipes.Count;
                SocialCallback.LearnRecipe(a, cook, sLtTalk[0], null, null);
                learned = mine.KnownRecipes.Count - before;
            }
            if (rude > 0)
            {
                sLtRun = new SocialInteractionA.Definition(sLtTalk[1], null, null, false).CreateInstance(mate, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                a.InteractionQueue.Add(sLtRun);
            }
            bool named = text.IndexOf("Action:") < 0;
            string v = recipe == 0 && rude == 0 ? "BROKEN" : recipe == 1 && home == 0 && alone == 0 && learned == 1 && rude == 1 && kind == 0 && good && named ? "FIXED" : "WRONG";
            return head + "recipe offered " + recipe + " (housemate " + home + ", on their own " + alone + "), learned " + learned + "; rude offered " + rude + " (a Good Sim " + (good ? kind.ToString() : "not tested") + "); names '" + text + "'; verdict: " + v;
        }
    }
}
