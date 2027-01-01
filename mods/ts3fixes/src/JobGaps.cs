using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Fishing;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Plumbing;
using Sims3.Gameplay.Pools;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;
using Queries = Sims3.Gameplay.Queries;

namespace Ts3Fixes
{
    // Four tests of the game that forget a case (docs/12727). All ON by default (EA bugs). No tuning change, nothing new in a save. Counters: would / done / errors.
    //   bathroomcounts [123970] architect: the all-in-one bathroom is no toilet, sink or shower for a job, the Sonic Shower no shower. Every yes of EA stays.
    //                            Also for the look at the finished lot (a toilet and a shower must be there), without which the job cannot be handed in.
    //   noboybeard     [123980] stylist: the facial hair job asks the sex but not the age, and children have no beard button.
    //   fishbowldrag   [123990] a fish dragged into a bowl counts only out of a Sim's pocket; now also from a fridge, a chest or the floor, for the selected Sim at home.
    //   dipreason      [124000] Join Skinny Dipping asks the swimmer's outfit, not the joiner's, and pushes the player's order as if it were the Sim's own idea.
    public static partial class Fixes
    {
        const int kJgpBath = 123970, kJgpBeard = 123980, kJgpFish = 123990, kJgpDip = 124000;
        static readonly Type sJgpNeed = typeof(InteriorDesigner.Renovation).GetNestedType("Requirement", kInstAll);
        static readonly FieldInfo sJgpTask = sJgpNeed == null ? null : sJgpNeed.GetField("mTaskId", kInstAll),
            sJgpDone = sJgpNeed == null ? null : sJgpNeed.GetField("mCompleted", kInstAll), sJgpPending = sJgpNeed == null ? null : sJgpNeed.GetField("mPendingAction", kInstAll),
            sJgpSpec = typeof(Job).GetField("Specification", kInstAll), sJgpLot = sJgpSpec == null ? null : sJgpSpec.FieldType.GetField("mLot", kInstAll);
        delegate bool JgpCouldFn(InteriorDesigner.Renovation.Action action);
        static readonly Type sJgpJoin = typeof(Pool).Assembly.GetType("Sims3.Gameplay.Pools.JoinSkinnyDipping"), sJgpAsk = typeof(Pool).Assembly.GetType("Sims3.Gameplay.Pools.AskToJoinSkinnyDipping"),
            sJgpJoinDef = sJgpJoin == null ? null : sJgpJoin.GetNestedType("Definition", kInstAll), sJgpSwimHere = typeof(Pool).Assembly.GetType("Sims3.Gameplay.Pools.SwimHere");
        static readonly FieldInfo sJgpSwim = sJgpSwimHere == null ? null : sJgpSwimHere.GetField("SkinnyDipSingleton", BindingFlags.Static | BindingFlags.Public);  // the player's Skinny Dip, on the water
        static InteractionInstance sJgpOrder;  // the Join or Ask order whose Run pushes right now; that Run never waits

        static void ApplyJobGaps()
        {
            if (sJgpTask == null || sJgpDone == null || sJgpPending == null || sJgpLot == null) AppliedLog().Add("bathroomcounts: not found: Requirement.mTaskId, mCompleted or mPendingAction, or the lot of a job");
            else
            {
                Patch(sJgpNeed, "CouldBeSatisfiedBy", new Type[] { typeof(InteriorDesigner.Renovation.Action) }, typeof(JgpNeedHook), "CouldHook", "CouldOrig");
                Patch(sJgpNeed, "ActionTaken", new Type[] { typeof(InteriorDesigner.Renovation.Action) }, typeof(JgpTakenHook), "TakenHook", "TakenOrig");
                Patch(typeof(InteriorDesigner.Renovation), "IsLotInValidState", Type.EmptyTypes, typeof(JgpLotHook), "ValidHook", "ValidOrig");
            }
            Patch(typeof(Stylist), "IsJobValidForSim", new Type[] { typeof(Sim), typeof(JobId) }, typeof(JgpBeardHook), "ValidHook", "ValidOrig");
            Patch(typeof(FishBowlBase), "OnHandToolDragDrop", Type.EmptyTypes, typeof(JgpBowlHook), "DropHook", "DropOrig");
            if (sJgpJoin == null || sJgpAsk == null || sJgpJoinDef == null || sJgpSwim == null) { AppliedLog().Add("dipreason: not found: JoinSkinnyDipping, AskToJoinSkinnyDipping or SwimHere.SkinnyDipSingleton"); return; }
            Patch(sJgpJoinDef, "Test", new Type[] { typeof(Sim), typeof(Sim), typeof(bool), typeof(GreyedOutTooltipCallback).MakeByRefType() }, typeof(JgpJoinTestHook), "TestHook", "TestOrig");
            Patch(sJgpJoin, "Run", Type.EmptyTypes, typeof(JgpJoinRunHook), "RunHook", "RunOrig");
            Patch(sJgpAsk, "Run", Type.EmptyTypes, typeof(JgpAskRunHook), "RunHook", "RunOrig");
            Patch(sJgpJoin, "PushSkinnyDippingInteraction", new Type[] { typeof(Sim), typeof(Pool), typeof(InteractionPriority), typeof(bool) }, typeof(JgpPushHook), "PushHook", "PushOrig");
        }

        // ---- bathroomcounts ----------------------------------------------------------------------------------------------

        static bool JgpIsPart(GameObject o, TaskId task)
        {
            bool shower = task == TaskId.Shower || task == TaskId.ShowerOrTub;
            if (o is AllInOneBathroom) return shower || task == TaskId.Toilet || task == TaskId.Sink;
            return shower && o is SonicShower;
        }

        static bool JgpCounts(object need, InteriorDesigner.Renovation.Action action)
        {
            int[] c = PatchCounters();
            try
            {
                if (action == null || !JgpIsPart(action.Item, (TaskId)sJgpTask.GetValue(need))) return false;
                if (!ShortcutOn("bathroomcounts")) { c[kJgpBath]++; return false; }
                c[kJgpBath + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kJgpBath + 2]++; return false; }
        }

        public class JgpNeedHook
        {
            public bool CouldHook(InteriorDesigner.Renovation.Action action) { return CouldOrig(action) || JgpCounts(this, action); }
            public bool CouldOrig(InteriorDesigner.Renovation.Action action) { return false; } // receives InteriorDesigner.Renovation.Requirement.CouldBeSatisfiedBy
        }

        // EA counts up only when a thing is put down while it suits. One put down before this fix (or with the switch off) was never counted, so taking it away must not
        // count down: the number never falls below what still stands there. One that was there from the start was never counted either.
        static bool JgpNeverCounted(object need, InteriorDesigner.Renovation.Action action)
        {
            try
            {
                if (action == null || (action.Change != InteriorDesigner.Renovation.ActionType.Sold && action.Change != InteriorDesigner.Renovation.ActionType.PlacedInFamilyInventory)) return false;
                if (!JgpIsPart(action.Item, (TaskId)sJgpTask.GetValue(need)) || !ShortcutOn("bathroomcounts") || sJgpPending.GetValue(need) != null) return false;
                int done = (int)sJgpDone.GetValue(need);
                if (done <= 0 || action.Origin == InteriorDesigner.Renovation.Origin.Existed) return true;
                InteriorDesigner.Renovation job = InteriorDesigner.ActiveRenovation;
                if (job == null) return false;
                JgpCouldFn suits = (JgpCouldFn)Bind(typeof(JgpCouldFn), need, sJgpNeed.GetMethod("CouldBeSatisfiedBy", kInstAll));
                int there = 0;
                foreach (InteriorDesigner.Renovation.Action other in job.ScoringActions)
                    if (other != action && other.Origin != InteriorDesigner.Renovation.Origin.Existed && suits(other)) there++;
                return done <= there;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kJgpBath + 2]++; return false; }
        }

        public class JgpTakenHook
        {
            public void TakenHook(InteriorDesigner.Renovation.Action action) { if (!JgpNeverCounted(this, action)) TakenOrig(action); }
            public void TakenOrig(InteriorDesigner.Renovation.Action action) { } // receives InteriorDesigner.Renovation.Requirement.ActionTaken
        }

        // EA's four questions about the finished lot once more, with the two things: a fridge, a toilet, a shower or tub, a bed for everyone.
        static bool JgpLotIsFine(InteriorDesigner.Renovation job)
        {
            int[] c = PatchCounters();
            try
            {
                Lot lot = (Lot)sJgpLot.GetValue(sJgpSpec.GetValue(job));
                uint both = Queries.CountObjects<AllInOneBathroom>(lot);
                if (both + Queries.CountObjects<SonicShower>(lot) < 1 || Queries.CountObjects<IFridge>(lot) < 1 || both + Queries.CountObjects<IToilet>(lot) < 1) return false;
                int people = 0, places = 0;
                foreach (SimDescription d in lot.Household.SimDescriptions) if (d.ChildOrAbove) people++;
                foreach (IBed bed in Queries.GetObjects<IBed>(lot)) places += bed.NumberOfSpots();
                if (places < people) return false;
                if (!ShortcutOn("bathroomcounts")) { c[kJgpBath]++; return false; }
                c[kJgpBath + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kJgpBath + 2]++; return false; }
        }

        public class JgpLotHook
        {
            public bool ValidHook() { return ValidOrig() || JgpLotIsFine((InteriorDesigner.Renovation)(object)this); }
            public bool ValidOrig() { return false; } // receives InteriorDesigner.Renovation.IsLotInValidState
        }

        // ---- noboybeard --------------------------------------------------------------------------------------------------

        static bool JgpTooYoung(Sim s, JobId id)
        {
            int[] c = PatchCounters();
            try
            {
                if (id != JobId.StylistFacialHair || s.SimDescription == null || s.SimDescription.TeenOrAbove) return false;
                if (!ShortcutOn("noboybeard")) { c[kJgpBeard]++; return false; }
                c[kJgpBeard + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kJgpBeard + 2]++; return false; }
        }

        public class JgpBeardHook
        {
            public static bool ValidHook(Sim s, JobId id) { return ValidOrig(s, id) && !JgpTooYoung(s, id); }
            public static bool ValidOrig(Sim s, JobId id) { return false; } // receives Stylist.IsJobValidForSim
        }

        // ---- fishbowldrag ------------------------------------------------------------------------------------------------

        // After EA's handler: the window takes the fish out of its old inventory only later, so EA's own question can be asked again.
        static void JgpDropped(FishBowlBase bowl)
        {
            int[] c = PatchCounters();
            try
            {
                Fish fish = bowl.FishInBowl;
                Sim me = Sim.ActiveActor;
                if (fish == null || me == null || me.LotHome == null || bowl.LotCurrent != me.LotHome) return;
                Inventory from = Inventory.ParentInventory(fish);
                if (from != null && from.Owner is Sim) return;  // out of a pocket: EA has told it
                if (!ShortcutOn("fishbowldrag")) { c[kJgpFish]++; return; }
                EventTracker.SendEvent(EventTypeId.kPutFishInFishbowl, me, bowl);
                c[kJgpFish + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kJgpFish + 2]++; }
        }

        public class JgpBowlHook
        {
            public void DropHook()
            {
                DropOrig();
                JgpDropped((FishBowlBase)(object)this);
            }
            public void DropOrig() { } // receives FishBowlBase.OnHandToolDragDrop
        }

        // ---- dipreason ---------------------------------------------------------------------------------------------------

        // EA's own test of Skinny Dip, with its reasons, for the one who joins. Only asked where EA's Join says yes.
        static bool JgpMayDip(Sim a, Sim swimmer, ref GreyedOutTooltipCallback why)
        {
            int[] c = PatchCounters();
            try
            {
                SwimmingInPool at = swimmer.Posture as SwimmingInPool;
                Pool pool = at == null ? null : at.ContainerPool as Pool;
                if (pool == null) return true;
                GreyedOutTooltipCallback reason = null;
                if (Pool.CanSkinnyDipAtLocation(a, pool.Position, ref reason)) return true;
                if (!ShortcutOn("dipreason")) { c[kJgpDip]++; return true; }
                why = reason;
                c[kJgpDip + 1]++;
                return false;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kJgpDip + 2]++; return true; }
        }

        // The player's order that EA's push would lose, as an order of the player; null = EA's push is right as it is. EA marks it as the Sim's own idea, and GetInPool
        // then refuses a tired or Hydrophobic Sim. The same order with the mark of the player does not help: EA's tuning allows GetInPool only to Sims by themselves, and
        // never to a tired one. The player's Skinny Dip is SwimHere, on the water. A guest who was asked still stays out when tired (a tired swimmer can drown) or not let in.
        static InteractionInstance JgpOrder(Sim actor, Pool pool, InteractionPriority priority, bool cancellable)
        {
            InteractionInstance order = sJgpOrder;
            if (order == null || order.Autonomous || pool == null) return null;
            if (order.InstanceActor != actor && !actor.IsSelectable && (actor.BuffManager.HasAnyElement(BuffNames.Fatigued, BuffNames.Exhausted)
                || pool.LotCurrent == null || !actor.IsAllowedInRoom(pool.LotCurrent.LotId, pool.RoomId))) return null;
            if (GetInPool.SkinnyDipSingleton.CreateInstance(pool, actor, priority, true, cancellable).Test()) return null;
            return JgpSwim(actor, pool, priority, cancellable);
        }

        // Skinny Dip as if the player had clicked the water of this pool, at the lane nearest to the Sim; null when the game's own test of that order says no.
        static InteractionInstance JgpSwim(Sim actor, Pool pool, InteractionPriority priority, bool cancellable)
        {
            if (pool is IBuildableFountain || pool.PoolPortalComponent == null) return null;
            GameObjectHit water = new GameObjectHit(GameObjectHitType.WaterPool);
            bool found = false;
            foreach (Slot lane in pool.PoolPortalComponent.GetRoutingSlotsForGroup(PoolPortalComponent.RoutingSlotGroup.Inside))
            {
                if (lane == Slot.None) continue;  // a closed lane
                Vector3 at = pool.GetPositionOfSlot(lane);
                if (found && (at - actor.Position).LengthSqr() >= (water.mPoint - actor.Position).LengthSqr()) continue;
                water.mPoint = at;
                found = true;
            }
            if (!found) return null;
            InteractionDefinition swim = (InteractionDefinition)sJgpSwim.GetValue(null);
            InteractionInstanceParameters p = new InteractionInstanceParameters(new InteractionObjectPair(swim, Terrain.Singleton), actor, priority, false, cancellable, water);
            GreyedOutTooltipCallback why = null;
            // SwimHere's own Test() asks only about the towel, so the definition is asked, as the menu does
            return InteractionDefinitionUtilities.IsPass(swim.Test(ref p, ref why)) ? swim.CreateInstanceFromParameters(ref p) : null;
        }

        static bool JgpPushed(Sim actor, Pool pool, InteractionPriority priority, bool cancellable)
        {
            int[] c = PatchCounters();
            try
            {
                InteractionInstance mine = JgpOrder(actor, pool, priority, cancellable);
                if (mine == null) return false;
                if (!ShortcutOn("dipreason")) { c[kJgpDip]++; return false; }
                if (!actor.InteractionQueue.PushAsContinuation(mine, true)) return false;
                c[kJgpDip + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[kJgpDip + 2]++; return false; }
        }

        public class JgpJoinTestHook
        {
            public bool TestHook(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback)
            {
                return TestOrig(a, target, isAutonomous, ref greyedOutTooltipCallback) && JgpMayDip(a, target, ref greyedOutTooltipCallback);
            }
            public bool TestOrig(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return false; } // receives JoinSkinnyDipping.Definition.Test
        }

        public class JgpJoinRunHook
        {
            public bool RunHook()
            {
                sJgpOrder = (InteractionInstance)(object)this;
                try { return RunOrig(); }
                finally { sJgpOrder = null; }
            }
            public bool RunOrig() { return false; } // receives JoinSkinnyDipping.Run
        }

        public class JgpAskRunHook
        {
            public bool RunHook()
            {
                sJgpOrder = (InteractionInstance)(object)this;
                try { return RunOrig(); }
                finally { sJgpOrder = null; }
            }
            public bool RunOrig() { return false; } // receives AskToJoinSkinnyDipping.Run
        }

        public class JgpPushHook
        {
            public static void PushHook(Sim actor, Pool pool, InteractionPriority priority, bool cancellableByPlayer)
            {
                if (!JgpPushed(actor, pool, priority, cancellableByPlayer)) PushOrig(actor, pool, priority, cancellableByPlayer);
            }
            public static void PushOrig(Sim actor, Pool pool, InteractionPriority priority, bool cancellableByPlayer) { } // receives JoinSkinnyDipping.PushSkinnyDippingInteraction
        }
    }
}
