using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.Gardening;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI.CAS;
using Sims3.UI.Controller;
using DreamsAndPromisesDelegateFunctions = Sims3.Gameplay.Objects.DreamsAndPromises.DreamsAndPromisesDelegateFunctions;

namespace Ts3Fixes
{
    // Wishes that EA judges wrongly (docs/12690), each switch ON by default (EA bug). No tuning change, nothing new in a save. Every judge asks EA first and
    // looks again only at the one wrong answer.
    public static partial class Fixes
    {
        const int kCwk = 122620;  // countwishkept: wishes thrown away after a part was done (off) / kept (on) / errors
        const int kPpldon = 122630;  // perfectplants: last plants that do not count (off) / counted (on) / errors
        const int kLad = 122640;  // ltwalreadydone: fulfilled wishes left open (off) / completed (on) / errors

        const int kKns = 122650;  // wishknownside: wrong answers and wrong numbers shown (off) / put right (on) / errors

        static void ApplyWishCounts()
        {
            Type[] node = new Type[] { typeof(ActiveDreamNode) };
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "LearnNTraitsAboutSimCheckFunction", node, typeof(CwkHook), "TraitsHook", "TraitsOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "CatchNNewTypesOfFishCheckFunction", node, typeof(CwkHook), "FishHook", "FishOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "FindOutSimIsEvilCheckFunction", node, typeof(KnsHook), "EvilHook", "EvilOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "LearnSimIsASnobCheckFunction", node, typeof(KnsHook), "SnobHook", "SnobOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "LearnNTraitsAboutSimCountFunction", node, typeof(KnsHook), "TextHook", "TextOrig");
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "HaveNDifferentPerfectPlantsFeedbackFunction", new Type[] { typeof(Event), typeof(ActiveDreamNode) }, typeof(PpldonHook), "PlantsHook", "PlantsOrig");
            if (sLtwPromises == null) AppliedLog().Add("ltwalreadydone: not found: DreamsAndPromisesManager.mPromiseNodes");
            else Patch(typeof(DreamsAndPromisesManager), "OnLifetimeWishChanged", Type.EmptyTypes, typeof(LadHook), "ChangedHook", "ChangedOrig");
        }

        // ---- countwishkept -------------------------------------------------------------------------------------------------
        // "Learn N traits about X" and "catch N new types of fish" are thrown away when fewer than N are left to find. What was found since the wish began is
        // in InternalCount, and it is also in the number already known, so EA's check counts it twice. Only what is still missing has to be left.
        internal static bool CwkEnough(int known, int wanted, float done, double all) { return known + Math.Max(1, wanted - (int)done) <= all; }

        static ActiveNodeBase.CheckResult CwkJudge(ActiveNodeBase.CheckResult ea, ActiveDreamNode node, bool fish)
        {
            if (ea != ActiveNodeBase.CheckResult.kThrowAway || node.InternalCount < 1f) return ea;
            int[] c = PatchCounters();
            try
            {
                bool enough;
                if (fish)
                {
                    Fishing skill = node.Owner.SkillManager.GetSkill<Fishing>(SkillNames.Fishing);
                    enough = skill != null && CwkEnough(skill.GetNumberOfTypesCaught(), node.NodeInstance.InputNumber, node.InternalCount, Fishing.NumberOfFishTypes);
                }
                else
                {
                    if (node.Subject.mType != DreamNodePrimitive.InputSubjectType.Sim) return ea;
                    IMiniSimDescription x = node.Subject.SimDescription;
                    IMiniRelationship r = x == null ? null : node.Owner.SimDescription.GetMiniRelationship(x);
                    if (r == null) return ea;
                    InformationLearnedAboutSim page = KnsPage(node);
                    if (page != null && !ShortcutOn("wishknownside")) return ea;  // EA looked at the other Sim's page: nothing was counted twice
                    enough = CwkEnough(page != null ? page.NumTraitsKnown() : r.KnownTraitsCount(x), node.NodeInstance.InputNumber, node.InternalCount, x.CountVisibleTraits());
                }
                if (!enough) return ea;
                if (!ShortcutOn("countwishkept")) { c[kCwk]++; return ea; }
                c[kCwk + 1]++;
                return ActiveNodeBase.CheckResult.kBecomeActive;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCwk + 2]++; return ea; }
        }

        public class CwkHook
        {
            public static ActiveNodeBase.CheckResult TraitsHook(ActiveDreamNode node) { return CwkJudge(KnsTraits(TraitsOrig(node), node), node, false); }
            public static ActiveNodeBase.CheckResult TraitsOrig(ActiveDreamNode node) { return default(ActiveNodeBase.CheckResult); } // receives LearnNTraitsAboutSimCheckFunction
            public static ActiveNodeBase.CheckResult FishHook(ActiveDreamNode node) { return CwkJudge(FishOrig(node), node, true); }
            public static ActiveNodeBase.CheckResult FishOrig(ActiveDreamNode node) { return default(ActiveNodeBase.CheckResult); } // receives CatchNNewTypesOfFishCheckFunction
        }

        // ---- wishknownside -------------------------------------------------------------------------------------------------
        // Relationship.KnownTraits(x) answers what X knows about the other Sim. The wishes "learn N traits about X", "find out X is evil" and "learn that X is a
        // snob" ask it for what their owner knows about X. So they look at the wrong page. A mini relationship (X is in another world) has one page only, the right one.
        static InformationLearnedAboutSim KnsPage(ActiveDreamNode node)
        {
            SimDescription x = node.Subject.SimDescription as SimDescription;
            Relationship r = x == null ? null : node.Owner.SimDescription.GetMiniRelationship(x) as Relationship;
            return r == null ? null : r.InformationAbout(x);
        }

        static ActiveNodeBase.CheckResult KnsAnswer(ActiveNodeBase.CheckResult ea, bool open)
        {
            ActiveNodeBase.CheckResult right = open ? ActiveNodeBase.CheckResult.kBecomeActive : ActiveNodeBase.CheckResult.kThrowAway;
            if (right == ea) return ea;
            if (!ShortcutOn("wishknownside")) { PatchCounters()[kKns]++; return ea; }
            PatchCounters()[kKns + 1]++;
            return right;
        }

        static ActiveNodeBase.CheckResult KnsTraits(ActiveNodeBase.CheckResult ea, ActiveDreamNode node)
        {
            try
            {
                if (node.Subject.mType != DreamNodePrimitive.InputSubjectType.Sim) return ea;
                InformationLearnedAboutSim page = KnsPage(node);
                if (page == null || !node.Subject.SimDescription.IsHuman) return ea;
                return KnsAnswer(ea, page.NumTraitsKnown() + node.NodeInstance.InputNumber <= node.Subject.SimDescription.CountVisibleTraits());
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kKns + 2]++; return ea; }
        }

        static ActiveNodeBase.CheckResult KnsTrait(ActiveNodeBase.CheckResult ea, ActiveDreamNode node, TraitNames trait)
        {
            try
            {
                if (node.Subject.mType != DreamNodePrimitive.InputSubjectType.Sim) return ea;
                InformationLearnedAboutSim page = KnsPage(node);
                if (page == null || !node.Subject.SimDescription.HasTrait((ulong)trait)) return ea;
                return KnsAnswer(ea, !page.KnowsTrait(trait));
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kKns + 2]++; return ea; }
        }

        public class KnsHook
        {
            public static ActiveNodeBase.CheckResult EvilHook(ActiveDreamNode node) { return KnsTrait(EvilOrig(node), node, TraitNames.Evil); }
            public static ActiveNodeBase.CheckResult EvilOrig(ActiveDreamNode node) { return default(ActiveNodeBase.CheckResult); } // receives FindOutSimIsEvilCheckFunction
            public static ActiveNodeBase.CheckResult SnobHook(ActiveDreamNode node) { return KnsTrait(SnobOrig(node), node, TraitNames.Snob); }
            public static ActiveNodeBase.CheckResult SnobOrig(ActiveDreamNode node) { return default(ActiveNodeBase.CheckResult); } // receives LearnSimIsASnobCheckFunction

            // "1/2" under the wish: EA shows what X knows about the owner. Shown here: what was learned since the wish began, which is what fulfils it.
            public static string TextHook(ActiveDreamNode node)
            {
                string ea = TextOrig(node);
                try
                {
                    if (node.Subject.mType != DreamNodePrimitive.InputSubjectType.Sim || KnsPage(node) == null) return ea;
                    string right = Localization.LocalizeString("Gameplay/Objects/DreamsAndPromises/DreamsAndPromisesDelegateFunctions:GeneralProgressText", (int)node.InternalCount, node.NodeInstance.InputNumber);
                    if (right == ea) return ea;
                    if (!ShortcutOn("wishknownside")) { PatchCounters()[kKns]++; return ea; }
                    PatchCounters()[kKns + 1]++;
                    return right;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kKns + 2]++; return ea; }
            }
            public static string TextOrig(ActiveDreamNode node) { return null; } // receives LearnNTraitsAboutSimCountFunction
        }

        // ---- perfectplants -------------------------------------------------------------------------------------------------
        // Plant.SetGrowthState sends "this plant is mature" before it sets the stage, so the judge of the lifetime wish does not see the plant that caused the
        // question. Here EA's count is made once more with that one plant as mature.
        static bool PpldonDone(Plant ripe, ActiveDreamNode node)
        {
            if (ripe == null || ripe.GrowthState >= PlantGrowthState.Mature || ripe.PlantDef == null || !PpldonPerfect(ripe) || node.Owner.LotHome == null || ripe.LotCurrent != node.Owner.LotHome) return false;
            List<string> kinds = new List<string>();
            foreach (Plant p in node.Owner.LotHome.GetObjects<Plant>())
                if ((p == ripe || p.GrowthState >= PlantGrowthState.Mature) && p.PlantDef != null && PpldonPerfect(p) && !kinds.Contains(p.PlantDef.PlantName)) kinds.Add(p.PlantDef.PlantName);
            return kinds.Contains(ripe.PlantDef.PlantName) && kinds.Count >= node.NodeInstance.InputNumber;
        }

        static bool PpldonPerfect(Plant p) { return QualityHelper.ComparesTo(Plant.GetQuality(p.QualityLevel), Quality.Perfect, QualityComparison.EqualOrBetter); }

        public class PpldonHook
        {
            public static FeedbackResult PlantsHook(Event e, ActiveDreamNode node)
            {
                FeedbackResult ea = PlantsOrig(e, node);
                if (ea == null || ea.Result || e == null || e.Id != EventTypeId.kGrewPlantToMaturity) return ea;
                int[] c = PatchCounters();
                try
                {
                    if (!PpldonDone(e.TargetObject as Plant, node)) return ea;
                    if (!ShortcutOn("perfectplants")) { c[kPpldon]++; return ea; }
                    c[kPpldon + 1]++;
                    return new FeedbackResult(true);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kPpldon + 2]++; return ea; }
            }
            public static FeedbackResult PlantsOrig(Event e, ActiveDreamNode node) { return null; } // receives HaveNDifferentPerfectPlantsFeedbackFunction
        }

        // ---- ltwalreadydone ------------------------------------------------------------------------------------------------
        // TryAddLifetimeWish tests a new lifetime wish and completes it at once when everything is done already. These two have no check function in the wish
        // data, only the one that answers their event, so nobody asks. That one is asked here, at the place of EA's own test: OnLifetimeWishChanged is called
        // only by TryAddLifetimeWish, right after the test and never for a Sim whose lifetime wish is fulfilled. Both read only the Sim, not the event.
        const uint kLadScience = 203587091u, kLadMajors = 203587192u;  // Scientific Specialist, Major Master

        static void LadAsk(DreamsAndPromisesManager m)
        {
            ActiveDreamNode[] slots = (ActiveDreamNode[])sLtwPromises.GetValue(m);
            ActiveDreamNode n = slots == null || slots.Length == 0 ? null : slots[0];
            if (n == null || n.NodeInstance == null || (n.PrimitiveId != kLadScience && n.PrimitiveId != kLadMajors) || n.IsComplete || !n.IsPromised) return;
            Sim s = n.Owner;
            if (s == null || s.CareerManager == null || s.SkillManager == null || s.SimDescription.HasCompletedLifetimeWish || s.SimDescription.LifetimeWish != n.PrimitiveId) return;
            if (!DreamsAndPromisesManager.RunFeedbackFunction(n, new Event(EventTypeId.kEventNone, s), false)) return;
            if (!ShortcutOn("ltwalreadydone")) { PatchCounters()[kLad]++; return; }
            n.RemoveListenerFromTracker();
            n.SetDebugComplete(ActiveDreamNode.DebugCompleteReasons.kGeneral);
            m.SetToUpdate(true, false);
            PatchCounters()[kLad + 1]++;
        }

        public class LadHook
        {
            public void ChangedHook()
            {
                try { LadAsk((DreamsAndPromisesManager)(object)this); }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kLad + 2]++; }
                ChangedOrig();
            }
            public void ChangedOrig() { } // receives DreamsAndPromisesManager.OnLifetimeWishChanged
        }
    }
}
