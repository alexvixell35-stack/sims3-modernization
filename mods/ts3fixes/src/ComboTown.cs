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
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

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

        static FieldInfo sCtTopics, sCtFollowers, sCtStarted;
        static CtWatch sCtWatch;  // the last one, for the check

        static void ApplyComboTown()
        {
            sCtTopics = typeof(Lot).GetField("mActiveTopics", kInstAll);
            Patch(typeof(FakeMetaAutonomySituation), "HasMetaAutonomyCheck", typeof(ComboVisitHook), "CheckHook", "CheckOrig");
            Patch(typeof(FakeMetaAutonomySituation.RouteToRabbitHole), "Init", new Type[] { typeof(FakeMetaAutonomySituation) }, typeof(ComboRouteHook), "InitHook", "InitOrig");
            Patch(typeof(Lot), "UpdateActiveTopics", typeof(ComboTopicHook), "UpdateHook", "UpdateOrig");
            Patch(typeof(RabbitHole.GetCaught), "ShouldPushOnSim", typeof(ComboPlaceHook), "PushHook", "PushOrig");
            Patch(typeof(OpportunityManager), "CheckTargetLotRequirement", typeof(ComboPlaceHook), "LotHook", "LotOrig");
            Type recital = typeof(SchoolRabbitHole).GetNestedType("AttendRecital", BindingFlags.Public | BindingFlags.NonPublic);
            sCtFollowers = recital == null ? null : recital.BaseType.GetField("mFollowerSimDescriptions", kInstAll);
            sCtStarted = recital == null ? null : recital.BaseType.GetField("HasStarted", kInstAll);
            if (sCtFollowers == null || sCtStarted == null) { AppliedLog().Add("comborecital: AttendRecital or its fields were not found, off"); return; }
            Patch(recital, "BeforeEnteringRabbitHole", typeof(ComboRecitalHook), "EnterHook", "EnterOrig");
            Patch(recital, "OnCompletion", typeof(ComboRecitalHook), "DoneHook", "DoneOrig");
        }

        static bool CtCount(string sw, int slot)
        {
            bool on = ShortcutOn(sw);
            PatchCounters()[on ? slot + 1 : slot]++;
            return on;
        }

        static bool CtVisit(RabbitHole rh) { return rh is ComboRabbitHole && CtGoal((ComboRabbitHole)rh) != null && CtCount("combovisitors", kCtVisit); }

        // Where a visitor of this combined building goes; null when no part has something to do (EA's own test, on the parts). The visit
        // (MetaRabbitHoleInteraction.Run) reads the tuning of the target's venue kind without a null test, and most combined buildings have
        // no kind of their own: then the visitor goes to the part, which has one and leads into the same building.
        static RabbitHole CtGoal(ComboRabbitHole combo)
        {
            foreach (RabbitHole part in combo.ContainedRabbitholes.Keys)
            {
                if (part == null || part.Interactions == null) continue;
                foreach (InteractionObjectPair p in part.Interactions)
                {
                    if (p == null || !(p.InteractionDefinition is IMetaRabbitHoleInteraction)) continue;
                    if (CtKind(combo)) return combo;
                    if (CtKind(part)) return part;
                    break;
                }
            }
            return null;
        }

        static bool CtKind(RabbitHole rh) { return MetaAutonomyManager.GetTuning(rh.GetMetaAutonomyVenueType()) != null; }

        // EA's draw among the buildings of the lot; null = leave it to EA's code (switch off, or no combined building there).
        static RabbitHole CtDraw(FakeMetaAutonomySituation visit)
        {
            if (visit.Lot == null || !ShortcutOn("combovisitors")) return null;
            List<RabbitHole> list = visit.Lot.GetObjects<RabbitHole>(visit.HasMetaAutonomyCheck);
            bool any = false;
            foreach (RabbitHole rh in list) if (rh is ComboRabbitHole) any = true;
            if (!any) return null;
            RabbitHole pick = list[RandomUtil.GetInt(list.Count - 1)];
            ComboRabbitHole combo = pick as ComboRabbitHole;
            return combo == null ? pick : CtGoal(combo);
        }

        // Derives from EA's base only to call its protected method directly; never instantiated.
        public class ComboRouteHook : ChildSituation<FakeMetaAutonomySituation>
        {
            ComboRouteHook() { }

            public void InitHook(FakeMetaAutonomySituation parent)
            {
                RabbitHole goal = CtDraw(parent);
                if (goal == null) { InitOrig(parent); return; }
                // as EA's Init does with its pick; both callbacks are EA's
                InteractionInstance go = CreateSituationSpecificInteraction(goal, parent.Worker, RabbitHole.EnterAndExitRabbitHole.Singleton, parent.Worker.ForcePushPriority(), null, CtCall(this, "OnRoute"), CtCall(this, "OnRouteFailed"));
                Sims3.Gameplay.ActorSystems.Children.ChildUtils.SetPosturePrecondition(go, CommodityKind.Standing);
                ForceSituationSpecificInteraction(parent.Worker, go);
            }
            public void InitOrig(FakeMetaAutonomySituation parent) { } // FakeMetaAutonomySituation.RouteToRabbitHole.Init
        }

        static Callback CtCall(object route, string name)
        {
            return (Callback)Bind(typeof(Callback), route, typeof(FakeMetaAutonomySituation.RouteToRabbitHole).GetMethod(name, kInstAll));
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
            public bool EnterHook()
            {
                bool ok = EnterOrig();
                try { if (ok) CtWatchStart((Interaction<Sim, RabbitHole>)(object)this); }
                catch (Exception) { PatchCounters()[kCtRecital + 2]++; }
                return ok;
            }
            public bool EnterOrig() { return true; } // SchoolRabbitHole.AttendRecital.BeforeEnteringRabbitHole

            // EA has just taken everybody off the list as "not here"; those who are inside go back on it before the credit is given.
            public void DoneHook()
            {
                try { CtBack((Interaction<Sim, RabbitHole>)(object)this); }
                catch (Exception) { PatchCounters()[kCtRecital + 2]++; }
                DoneOrig();
            }
            public void DoneOrig() { } // SchoolRabbitHole.AttendRecital.OnCompletion
        }

        // Looks every two Sim minutes, while the performer waits, whether everybody who comes is inside, and then starts as EA does.
        sealed class CtWatch
        {
            public Interaction<Sim, RabbitHole> Recital;
            public AlarmHandle Alarm;

            public void Pass()
            {
                bool over = true;
                try { over = Recital.Actor == null || Recital.Actor.CurrentInteraction != Recital || (bool)sCtStarted.GetValue(Recital) || CtStart(Recital); }
                catch (Exception) { PatchCounters()[kCtRecital + 2]++; }
                if (!over) return;
                AlarmManager.Global.RemoveAlarm(Alarm);
                if (sCtWatch == this) sCtWatch = null;
            }
        }

        static void CtWatchStart(Interaction<Sim, RabbitHole> recital)
        {
            if (recital.Target == null || !RhPiece(recital.Target)) return;
            sCtWatch = new CtWatch { Recital = recital };
            sCtWatch.Alarm = AlarmManager.Global.AddAlarmRepeating(2f, TimeUnit.Minutes, sCtWatch.Pass, 2f, TimeUnit.Minutes, "Ts3Fixes comborecital", AlarmType.NeverPersisted, null);
        }

        static bool CtStart(Interaction<Sim, RabbitHole> recital)
        {
            if (!CtAllIn(recital) || !CtCount("comborecital", kCtRecital)) return false;
            recital.StartStages();
            sCtStarted.SetValue(recital, true);
            return true;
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
