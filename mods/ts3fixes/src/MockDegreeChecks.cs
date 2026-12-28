using System;
using System.Collections.Generic;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of MockDegree.cs (docs/12594). force: another adult of the selected Sim's household gets a degree the selected Sim knows of; the options on that
    // Sim are asked, and when the talk is offered it is ordered. good: the same, and the other Sim has only the Good trait, so is insulted; force takes that trait away. result: what became of it.
    public static partial class Fixes
    {
        static Sim sMkdTarget;
        static float sMkdLiking;
        static InteractionInstance sMkdRun;
        static bool sMkdSeen;

        public static object MockdegreeCheck(string what)
        {
            string line;
            try { line = what == "result" ? MkdResult() : what == "force" ? MkdForce(false) : what == "good" ? MkdForce(true) : "mockdegree <force|good|result>"; }
            catch (Exception ex) { line = "mockdegree " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }

        static string MkdResult()
        {
            int[] c = PatchCounters(); int s = kMkdSlot;
            Sim a = PlumbBob.SelectedActor;
            string end = "";
            if (sMkdRun != null && a != null)
            {
                bool queued = false;
                foreach (InteractionInstance i in a.InteractionQueue.InteractionList) if (i == sMkdRun) queued = true;
                float now = a.GetRelationship(sMkdTarget, true).LTR.Liking;
                end = ", ordered: " + (queued ? "still in the queue" : "over") + ", liking " + sMkdLiking.ToString("0") + " -> " + now.ToString("0") + (now < sMkdLiking ? " (went down)" : now > sMkdLiking ? " (went up)" : "") + ", taken as " + MkdTaken();
            }
            return "mockdegree result (switch " + (ShortcutOn("mockdegree") ? "on" : "off") + "): would " + s + "=" + c[s] + ", Sims " + c[s + 1] + ", offers " + (s + 2) + "=" + c[s + 2] + ", errors " + (s + 3) + "=" + c[s + 3] + end;
        }

        static string MkdTaken()
        {
            SocialInteractionA run = sMkdRun as SocialInteractionA;
            return run == null || run.TargetEffect == null ? "nothing" : run.TargetEffect.RHS.STEffectCommodity.ToString();
        }

        static string MkdForce(bool good)
        {
            bool on = ShortcutOn("mockdegree");
            string head = "mockdegree " + (good ? "good" : "force") + " (switch " + (on ? "on" : "off") + "): ";
            sMkdRun = null;
            Sim a = PlumbBob.SelectedActor;
            if (a == null) return head + "no selected Sim; verdict: UNKNOWN";
            sMkdTarget = null;
            foreach (Sim s in a.Household.Sims) if (s != a && s.IsHuman && s.SimDescription.TeenOrAbove) { sMkdTarget = s; break; }
            if (sMkdTarget == null || sMkdTarget.CareerManager == null || sMkdTarget.CareerManager.DegreeManager == null) return head + "no second Sim; verdict: UNKNOWN";
            AcademicDegreeManager m = sMkdTarget.CareerManager.DegreeManager;
            if (!m.HasCompletedAnyDegree())
            {
                AcademicDegreeNames name = AcademicDegreeManager.ChooseRandomDegree();
                m.AddNewDegree(name, AcademicDegreeManager.GetRequiredNumberOfCredits(name));
            }
            TraitManager tm = sMkdTarget.TraitManager;
            if (good) { tm.RemoveAllElements(); tm.AddElement(TraitNames.Good); }  // the active household is not always the one the test made
            if (good && !tm.HasElement(TraitNames.Good)) return head + "the other Sim is not Good; verdict: UNKNOWN";
            if (!good && on) { tm.RemoveElement(TraitNames.Good); tm.RemoveElement(TraitNames.Friendly); }
            Relationship r = a.GetRelationship(sMkdTarget, true);
            List<AcademicDegreeNames> known = r.InformationAbout(sMkdTarget).Degrees;
            List<InteractionObjectPair> offers = new List<InteractionObjectPair>();
            known.Clear();
            int entries = MkdOffers(a, offers), unknown = offers.Count;
            foreach (Sims3.UI.Hud.IDegreeEntry e in m.GetCompletedDegreeEntries()) known.Add((AcademicDegreeNames)e.DegreeGuid);
            offers.Clear();
            MkdOffers(a, offers);
            string text = "none", mocked = ActionData.Get(kMkdAction).GetPassiveText(a, sMkdTarget);
            if (offers.Count > 0)
            {
                InteractionInstanceParameters q = new InteractionInstanceParameters(offers[0], a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                text = offers[0].InteractionDefinition.GetInteractionName(ref q);
                sMkdLiking = r.LTR.Liking;
                sMkdRun = offers[0].InteractionDefinition.CreateInstance(sMkdTarget, a, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                a.InteractionQueue.Add(sMkdRun);
            }
            bool named = text.Length > 4 && text.IndexOf("Gameplay/") < 0 && text.IndexOf("Action:") < 0 && mocked.IndexOf("Action:") < 0;
            string v = known.Count == 0 || entries == 0 ? "UNKNOWN" : unknown == 0 && offers.Count == known.Count && named ? "FIXED" : unknown == 0 && offers.Count == 0 ? "BROKEN" : "WRONG";
            return head + "the other is " + (tm.HasElement(TraitNames.Good) ? "Good" : "not Good") + ", entries on the Sim " + entries + ", offers while the degree is unknown " + unknown + ", known " + offers.Count + ": '" + text + "', the other sees '" + mocked + "'; verdict: " + v;
        }

        static int MkdOffers(Sim a, List<InteractionObjectPair> to)
        {
            int n = 0;
            foreach (InteractionObjectPair iop in sMkdTarget.Interactions)
                if (iop.InteractionDefinition == MakeFunOfDegree.Singleton) { n++; iop.AddInteractions(a, to); }
            return n;
        }
    }
}
