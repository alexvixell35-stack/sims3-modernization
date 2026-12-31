using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Academics;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Skills;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;
using Sims3.SimIFace.Enums;
using Sims3.UI.Hud;

namespace Ts3Fixes
{
    // Four small slips of the game (docs/12664), each with its own switch, ON by default (EA bugs). No tuning change, nothing new in a save.
    public static partial class Fixes
    {
        // would (off) / fixed (on) / errors each; two spare after each
        const int kAmjWould = 121520, kCtkWould = 121525, kOblWould = 121530, kTtcWould = 121535;

        // ---- askmajor ----------------------------------------------------------------------------------------------------
        // "Ask About Major" is offered when the other Sim has a FINISHED degree the asker does not know, but the talk itself picks from the UNFINISHED ones. An
        // ordinary student is never asked, and a graduate who studies no more is asked and gives no answer. Here the offer goes by the rule of the talk.
        static readonly Type sAmjMajor = typeof(AskAboutDegree).GetNestedType("MajorDefinition", BindingFlags.Public | BindingFlags.NonPublic);

        static void ApplyAskMajor()
        {
            if (sAmjMajor == null) { AppliedLog().Add("askmajor: AskAboutDegree.MajorDefinition not found"); return; }
            Patch(sAmjMajor, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(AmjHook), "TestHook", "TestOrig");
        }

        // EA's conditions in EA's order, with the degrees CreateInstance takes.
        static bool AmjAsk(Sim a, Sim target)
        {
            if (!ActiveTopic.HasTopic(a, "During University") && !ActiveTopic.HasTopic(target, "During University")) return false;
            if (!a.Posture.AllowsNormalSocials() || !target.Posture.AllowsNormalSocials() || a.NeedsToBeGreeted(target)) return false;
            if (target.CareerManager == null || target.CareerManager.DegreeManager == null) return false;
            Relationship r = a.GetRelationship(target, false);
            if (r == null) return false;
            InformationLearnedAboutSim known = r.InformationAbout(target);
            foreach (IDegreeEntry d in target.CareerManager.DegreeManager.GetDegreeEntries())
                if (!d.IsDegreeCompleted && !known.KnowsDegree((AcademicDegreeNames)d.DegreeGuid)) return true;
            return false;
        }

        static bool AmjAnswer(Sim a, Sim target, bool ea)
        {
            int[] c = PatchCounters();
            try
            {
                bool ask = AmjAsk(a, target);
                if (ask == ea) return ea;
                if (!ShortcutOn("askmajor")) { c[kAmjWould]++; return ea; }
                c[kAmjWould + 1]++;
                return ask;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kAmjWould + 2]++; }
            return ea;
        }

        public class AmjHook
        {
            protected bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return AmjAnswer(a, target, TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback));
            }
            protected bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives AskAboutDegree.MajorDefinition.Test
        }

        // ---- cardtrickskill ----------------------------------------------------------------------------------------------
        // Every trick tells the animation the level of the skill Performance Artist, which a magician rarely has, so the card trick always looks like a beginner's.
        // EA asks the trick first whether the animation wants a level (UseJazzSkillLevelParameter). Here the magician's trick sets its own level there and answers no.
        static void ApplyCardTrickSkill()
        {
            Patch(typeof(MagicianCareer.MagicianSoloTricks), "get_UseJazzSkillLevelParameter", Type.EmptyTypes, typeof(CtkHook), "UseHook", "UseOrig");
        }

        // A hired performer counts as level 10 in EA's own Run.
        static SkillLevel CtkLevel(Sim s)
        {
            if (s.Service is PerformerBase) return SkillLevel.expert;
            return s.SkillManager.GetSkillLevelParameterForJazzGraph(s.OccupationAsPerformanceCareer.GetAssociatedSkill());
        }

        // Did this set the level?
        static bool CtkSet(PerformanceCareer.PerformanceTrick trick)
        {
            int[] c = PatchCounters();
            try
            {
                Sim s = trick.Actor;
                if (s == null || trick.mCurrentStateMachine == null || (s.OccupationAsPerformanceCareer == null && !(s.Service is PerformerBase))) return false;
                SkillLevel own = CtkLevel(s);
                if (own == s.SkillManager.GetSkillLevelParameterForJazzGraph(SkillNames.PerformanceArtist)) return false;
                if (!ShortcutOn("cardtrickskill")) { c[kCtkWould]++; return false; }
                trick.mCurrentStateMachine.SetParameter("PerformerSkill", own);
                c[kCtkWould + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kCtkWould + 2]++; }
            return false;
        }

        public class CtkHook
        {
            protected bool UseHook() { return UseOrig() && !CtkSet((PerformanceCareer.PerformanceTrick)(object)this); }
            protected bool UseOrig() { return true; } // receives MagicianSoloTricks.get_UseJazzSkillLevelParameter
        }

        // ---- onebottle ---------------------------------------------------------------------------------------------------
        // Give Bottle at a high chair tests for a bottle or a bowl only when the order starts. Two Sims under way at once both give one; the second takes the place of
        // the first, which nobody ever clears away. Here it is tested again after the walk, as EA's Give Baby Food does for the bowl, before the Sim starts anything.
        static readonly Type sOblGive = typeof(HighChairBase).GetNestedType("GiveBottle", BindingFlags.Public | BindingFlags.NonPublic);
        static ObjectGuid sOblChair = ObjectGuid.InvalidObjectGuid, sOblBottle = ObjectGuid.InvalidObjectGuid;  // the last bottle given, for the count with the switch off

        static void ApplyOneBottle()
        {
            if (sOblGive == null) { AppliedLog().Add("onebottle: HighChairBase.GiveBottle not found"); return; }
            Patch(sOblGive, "Run", Type.EmptyTypes, typeof(OblHook), "RunHook", "RunOrig");
        }

        static bool OblServed(HighChairBase chair) { return chair.BabyBottle != null || chair.FoodBowl != null; }

        // A bottle was put on this chair: is the one before still in the world?
        static void OblGiven(HighChairBase chair)
        {
            if (chair == null || chair.BabyBottle == null) return;
            ObjectGuid now = chair.BabyBottle.ObjectId;
            if (sOblChair == chair.ObjectId && sOblBottle != now && Simulator.GetProxy(sOblBottle) != null) PatchCounters()[kOblWould]++;
            sOblChair = chair.ObjectId;
            sOblBottle = now;
        }

        public class OblHook
        {
            protected bool RunHook()
            {
                Interaction<Sim, HighChair> give = (Interaction<Sim, HighChair>)(object)this;
                if (!ShortcutOn("onebottle"))
                {
                    bool r = RunOrig();
                    if (r) OblGiven(give.Target);
                    return r;
                }
                // EA's own walk; its Run then finds the Sim in place
                if (!OblServed(give.Target) && !give.Actor.RouteToSlot(give.Target, Slot.RoutingSlot_0)) return false;
                if (OblServed(give.Target)) { PatchCounters()[kOblWould + 1]++; return false; }
                return RunOrig();
            }
            protected bool RunOrig() { return false; } // receives HighChairBase.GiveBottle.Run
        }

        // ---- traintrychoice ----------------------------------------------------------------------------------------------
        // A WooHoo trip on the hover train is made from one shared definition, and the station, WooHoo and Try for Baby are written into that. The order reads
        // the station when it starts, but WooHoo and Try for Baby only after the whole trip, so a second couple who set off meanwhile change them for the first.
        // Here each order gets a definition of its own, as in the menu.
        static readonly Type sTtcTrip = typeof(HoverTrainStation).GetNestedType("TravelToWith", BindingFlags.Public | BindingFlags.NonPublic),
            sTtcItem = sTtcTrip == null ? null : sTtcTrip.GetNestedType("ItemDefinition", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sTtcShared = sTtcTrip == null ? null : sTtcTrip.GetField("ItemSingleton", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic),
            sTtcWoo = sTtcItem == null ? null : sTtcItem.GetField("mIsWooHoo", kInstAll), sTtcBaby = sTtcItem == null ? null : sTtcItem.GetField("mIsTryForBaby", kInstAll);

        static void ApplyTrainTryChoice()
        {
            if (sTtcShared == null || sTtcWoo == null || sTtcBaby == null) { AppliedLog().Add("traintrychoice: a field of HoverTrainStation.TravelToWith not found"); return; }
            Patch(typeof(HoverTrainStation.WooHooSocialInteraction), "PushWooHooOrTryForBaby", new Type[] { typeof(Sim), typeof(Sim), typeof(bool) }, typeof(TtcHook), "PushHook", "PushOrig");
        }

        static void TtcOwn(bool tryForBaby)
        {
            int[] c = PatchCounters();
            try
            {
                if (ShortcutOn("traintrychoice")) { sTtcShared.SetValue(null, Activator.CreateInstance(sTtcItem)); c[kTtcWould + 1]++; return; }
                object d = sTtcShared.GetValue(null);
                if (d != null && (bool)sTtcWoo.GetValue(d) && (bool)sTtcBaby.GetValue(d) != tryForBaby) c[kTtcWould]++;  // the last trip had the other choice (it may be long over)
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kTtcWould + 2]++; }
        }

        public class TtcHook
        {
            void PushHook(Sim actor, Sim target, bool tryForBaby)
            {
                TtcOwn(tryForBaby);
                PushOrig(actor, target, tryForBaby);
            }
            void PushOrig(Sim actor, Sim target, bool tryForBaby) { } // receives HoverTrainStation.WooHooSocialInteraction.PushWooHooOrTryForBaby
        }
    }
}
