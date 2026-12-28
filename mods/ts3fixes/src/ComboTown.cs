using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.RabbitHoles;
using Sims3.Gameplay.Opportunities;
using Sims3.Gameplay.Services;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // docs/12571, EA bug fixes, on by default. [read in decompiled code]
    // A combined building (docs/551) keeps its places as parts that stand outside the town; EA's code on these spots looks at the building
    // only, finds none of the places, and goes on as if they did not exist. Nothing new in a save.
    // combovisitors: the visitors EA sends to a building with something to do inside (FakeMetaAutonomy) never go to a combined one. The lot
    //   list is FmsEaLot (FakeMetaSeen.cs), so it needs fakemetaseen or fakemetabackoff (both on by default). [120600-120602]
    // combotopics: a restaurant, bookstore or theatre gives Sims on its lot something to talk about; one inside a combined building did
    //   not. [120603-120605]
    // comborecital: at a school in a combined building the performer never sees the family arrive, waits the full hour, and another child
    //   with the same recital gets no credit. [120606-120608]
    // comboplace: a Sim who works in a part was not seen as at work when an opportunity wants them in the building, and an opportunity that
    //   belongs to a lot was cancelled there after building. [120609-120611]
    // Counters, three each: would (off) / fixed (on) / errors.
    public static partial class Fixes
    {
        const int kCtVisit = 120600, kCtTopic = 120603, kCtRecital = 120606, kCtPlace = 120609;

        static FieldInfo sCtTopics, sCtFollowers;

        static void ApplyComboTown()
        {
            sCtTopics = typeof(Lot).GetField("mActiveTopics", kInstAll);
            Patch(typeof(FakeMetaAutonomySituation), "HasMetaAutonomyCheck", typeof(ComboVisitHook), "CheckHook", "CheckOrig");
            Patch(typeof(Lot), "UpdateActiveTopics", typeof(ComboTopicHook), "UpdateHook", "UpdateOrig");
            Patch(typeof(RabbitHole.GetCaught), "ShouldPushOnSim", typeof(ComboPlaceHook), "PushHook", "PushOrig");
            Patch(typeof(OpportunityManager), "CheckTargetLotRequirement", typeof(ComboPlaceHook), "LotHook", "LotOrig");
            Type recital = typeof(SchoolRabbitHole).GetNestedType("AttendRecital", BindingFlags.Public | BindingFlags.NonPublic);
            sCtFollowers = recital == null ? null : recital.BaseType.GetField("mFollowerSimDescriptions", kInstAll);
            if (sCtFollowers == null) { AppliedLog().Add("comborecital: AttendRecital or its follower list was not found, off"); return; }
            Patch(recital, "get_TimeToWaitBeforeStartingStages", typeof(ComboRecitalHook), "WaitHook", "WaitOrig");
            Patch(recital, "OnCompletion", typeof(ComboRecitalHook), "DoneHook", "DoneOrig");
        }

        static bool CtCount(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        // Has a part of this combined building something for a visitor to do? EA's own test, on the parts.
        static bool CtVisit(RabbitHole rh)
        {
            ComboRabbitHole combo = rh as ComboRabbitHole;
            if (combo == null) return false;
            foreach (RabbitHole part in combo.ContainedRabbitholes.Keys)
            {
                if (part == null || part.Interactions == null) continue;
                foreach (InteractionObjectPair p in part.Interactions)
                    if (p != null && p.InteractionDefinition is IMetaRabbitHoleInteraction) return CtCount("combovisitors", kCtVisit);
            }
            return false;
        }

        public class ComboVisitHook
        {
            public bool CheckHook(RabbitHole rabbitHole) { return CheckOrig(rabbitHole) || CtVisit(rabbitHole); }
            public bool CheckOrig(RabbitHole rabbitHole) { return false; } // FakeMetaAutonomySituation.HasMetaAutonomyCheck
        }

        public class ComboTopicHook
        {
            public void UpdateHook()
            {
                UpdateOrig();
                try { CtTopics((Lot)(object)this); }
                catch (Exception) { PatchCounters()[kCtTopic + 2]++; }
            }
            public void UpdateOrig() { } // Lot.UpdateActiveTopics
        }

        static void CtTopics(Lot lot)
        {
            List<ActiveTopic> topics = sCtTopics == null ? null : sCtTopics.GetValue(lot) as List<ActiveTopic>;
            if (topics == null) return;
            foreach (ComboRabbitHole combo in lot.GetObjects<ComboRabbitHole>())
                foreach (RabbitHole part in combo.ContainedRabbitholes.Keys)
                {
                    ActiveTopic topic = part == null ? null : part.GetActiveTopic();
                    if (topic != null && CtCount("combotopics", kCtTopic)) topics.Add(topic);
                }
        }

        // comborecital: is this Sim on the way to, or at, the recital in this part?
        static bool CtAttends(Sim sim, RabbitHole part)
        {
            if (sim == null || sim.InteractionQueue == null) return false;
            foreach (InteractionInstance i in sim.InteractionQueue.InteractionList)
                if (i is Sims3.Gameplay.Interfaces.ICanSatisfyAfterschoolRecitalOrAuditionOpportunity && i.Target == part) return true;
            return false;
        }

        public class ComboRecitalHook
        {
            // Asked by EA in every round of the wait. Everybody who comes is inside: no more waiting.
            public float WaitHook()
            {
                float wait = WaitOrig();
                try { return CtAllIn((Interaction<Sim, RabbitHole>)(object)this) && CtCount("comborecital", kCtRecital) ? 0f : wait; }
                catch (Exception) { PatchCounters()[kCtRecital + 2]++; return wait; }
            }
            public float WaitOrig() { return 0f; } // SchoolRabbitHole.AttendRecital.get_TimeToWaitBeforeStartingStages

            // EA has just taken everybody off the list as "not here"; those who are inside go back on it before the credit is given.
            public void DoneHook()
            {
                try { CtBack((Interaction<Sim, RabbitHole>)(object)this); }
                catch (Exception) { PatchCounters()[kCtRecital + 2]++; }
                DoneOrig();
            }
            public void DoneOrig() { } // SchoolRabbitHole.AttendRecital.OnCompletion
        }

        static bool CtAllIn(Interaction<Sim, RabbitHole> recital)
        {
            RabbitHole part = recital.Target;
            if (part == null || !RhPiece(part)) return false;
            int inside = 0;
            foreach (ulong id in (List<ulong>)sCtFollowers.GetValue(recital))
            {
                SimDescription sd = SimDescription.Find(id);
                Sim sim = sd == null ? null : sd.CreatedSim;
                if (!CtAttends(sim, part)) continue;  // EA gives up on this one
                if (sim.RabbitHoleCurrent != part.RabbitHoleProxy) return false;
                inside++;
            }
            return inside > 0;
        }

        static void CtBack(Interaction<Sim, RabbitHole> recital)
        {
            RabbitHole part = recital.Target;
            if (part == null || !RhPiece(part) || recital.Actor.Household == null) return;
            List<ulong> list = (List<ulong>)sCtFollowers.GetValue(recital);
            foreach (Sim sim in recital.Actor.Household.Sims)
            {
                if (sim == recital.Actor || sim.RabbitHoleCurrent != part.RabbitHoleProxy || !CtAttends(sim, part)) continue;
                ulong id = sim.SimDescription.SimDescriptionId;
                if (!list.Contains(id) && CtCount("comborecital", kCtRecital)) list.Add(id);
            }
        }

        public static class ComboPlaceHook
        {
            public static bool PushHook(Sim sim, RabbitHole target)
            {
                bool push = PushOrig(sim, target);
                try { return push && !(CtBusyThere(sim, target) && CtCount("comboplace", kCtPlace)); }
                catch (Exception) { PatchCounters()[kCtPlace + 2]++; return push; }
            }
            public static bool PushOrig(Sim sim, RabbitHole target) { return false; } // RabbitHole.GetCaught.ShouldPushOnSim

            public static bool LotHook(Opportunity op, Lot lot)
            {
                bool ok = LotOrig(op, lot);
                try { return ok || CtLotHas(op, lot) && CtCount("comboplace", kCtPlace); }
                catch (Exception) { PatchCounters()[kCtPlace + 2]++; return ok; }
            }
            public static bool LotOrig(Opportunity op, Lot lot) { return false; } // OpportunityManager.CheckTargetLotRequirement
        }

        // EA's two reasons not to send the Sim (a work day there, or busy there), for a part of this building.
        static bool CtBusyThere(Sim sim, RabbitHole building)
        {
            Career job = sim.OccupationAsCareer;
            RabbitHole work = job == null || job.CareerLoc == null ? null : job.CareerLoc.Owner;
            if (work != null && RhPiece(work) && work.RabbitHoleProxy == building && (sim.IsAtWork || job.IsWorkDay)) return true;
            InteractionInstance now = sim.CurrentInteraction;
            RabbitHole there = now is RabbitHole.RabbitHoleInteraction<Sim, RabbitHole> ? now.Target as RabbitHole : null;
            return there != null && RhPiece(there) && there.RabbitHoleProxy == building;
        }

        static bool CtLotHas(Opportunity op, Lot lot)
        {
            Opportunity.OpportunitySharedData.RequirementInfo need = op.GetLotTargetRequirement();
            if (need == null || need.mType != RequirementType.WorldHasRabbitHoleType) return false;
            foreach (ComboRabbitHole combo in lot.GetObjects<ComboRabbitHole>())
                foreach (RabbitHole part in combo.ContainedRabbitholes.Keys)
                    if (part != null && part.Guid == (RabbitHoleType)need.mGuid) return true;
            return false;
        }
    }
}
