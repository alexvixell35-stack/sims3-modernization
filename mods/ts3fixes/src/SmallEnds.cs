using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.ActorSystems.Children;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.DreamsAndPromises;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.DreamsAndPromises;
using Sims3.Gameplay.Objects.HobbiesSkills;
using Sims3.Gameplay.Objects.Seating;
using Sims3.Gameplay.Socializing;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Four small ends the game forgets (docs/12729), all ON by default (EA bugs). No tuning change, nothing new in a save.
    //  firepitends   PicnicSituation.EndPicnic only stops the broadcaster, so those who were counted in as family or friends stay "at a picnic", and the fire pit
    //                keeps the finished gathering and never starts another. Here it is exited and the pit is free again. Finished ones of an old save: once after loading.
    //                Picnic baskets end another way and are left alone (PicnicExit.cs, docs/645).
    //  rockhungry    RockingChair.Rock asks about its time only when the child is not sleepy; a sleepy child who is too hungry to sleep is rocked for ever.
    //  coursefun     HorseJump.RunJumpingCourse never begins its own gains (Fun 40 an hour in EA's table); HorseJump.Jump does. The rider gets only what any ride gives,
    //                and each jump of the course takes the missing Fun for "full", which ends the ride early.
    //  threeromances the wish for three romances at once has no trigger and no check in EA's table, so nothing ever fulfils it.
    public static partial class Fixes
    {
        const int kSmeFire = 124040, kSmeRock = 124050, kSmeCourse = 124060, kSmeWish = 124070;  // would (off) / done (on) / errors
        const uint kSmeRomances = 2483924864u;  // "$n simultaneous lovers" in EA's table of wishes

        static readonly FieldInfo sSmeAt = typeof(PicnicSituation.BeAtPicnic).GetField("mSims", kInstAll);
        static readonly FieldInfo sSmePitOf = typeof(PicnicSituation).GetField("mBasket", kInstAll), sSmeCaller = typeof(PicnicSituation).GetField("mBroadcaster", kInstAll);
        static readonly FieldInfo sSmeChild = typeof(RockingChair.Rock).GetField("mCarriedChild", kInstAll);
        static readonly Type sSmeCourse = typeof(HorseJump).GetNestedType("RunJumpingCourse", BindingFlags.Public | BindingFlags.NonPublic);
        static readonly FieldInfo sSmeActive = typeof(InteractionInstance).GetField("mActiveCommodityUpdates", kInstAll);
        static bool sSmeEnded;  // the check only: its ride ended its gains itself, before EA's clean-up
        static bool sSmeAsEa;  // the check only: this one end is EA's, as in a save made without the fix

        static void ApplySmallEnds()
        {
            if (sSmeAt == null || sSmePitOf == null || sSmeCaller == null) AppliedLog().Add("firepitends: not found: a field of PicnicSituation");
            else
            {
                Patch(typeof(PicnicSituation), "EndPicnic", Type.EmptyTypes, typeof(SmeFireHook), "EndHook", "EndOrig");
                World.OnWorldLoadFinishedEventHandler -= SmeLoaded;
                World.OnWorldLoadFinishedEventHandler += SmeLoaded;
            }
            if (sSmeChild == null) AppliedLog().Add("rockhungry: not found: RockingChair.Rock.mCarriedChild");
            else Patch(typeof(RockingChair.Rock), "RockLoop", new Type[] { typeof(StateMachineClient), typeof(InteractionInstance.LoopData) }, typeof(SmeRockHook), "LoopHook", "LoopOrig");
            if (sSmeCourse == null || sSmeActive == null) AppliedLog().Add("coursefun: not found: HorseJump.RunJumpingCourse or InteractionInstance.mActiveCommodityUpdates");
            else
            {
                Patch(sSmeCourse, "DoPlan", new Type[] { typeof(Route), typeof(bool), typeof(bool).MakeByRefType() }, typeof(SmeCoursePlanHook), "PlanHook", "PlanOrig");
                Patch(sSmeCourse, "Run", Type.EmptyTypes, typeof(SmeCourseRunHook), "RunHook", "RunOrig");
            }
            Patch(typeof(DreamsAndPromisesDelegateFunctions), "DefaultCheckFunction", new Type[] { typeof(ActiveDreamNode) }, typeof(SmeWishHook), "CheckHook", "CheckOrig");
        }

        // ---- firepitends ----

        public class SmeFireHook
        {
            public void EndHook()
            {
                EndOrig();
                SmeEnded(this);
            }
            public void EndOrig() { }  // receives PicnicSituation.EndPicnic
        }

        static void SmeEnded(object situation)
        {
            if (sSmeAsEa || situation is PicnicBasketSituation) return;
            try { SmeRelease(situation as PicnicSituation); }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSmeFire + 2]++; }
        }

        // A gathering that is over but never left: everybody in it gets his role and motive back, and the fire pit may start the next one.
        static void SmeRelease(PicnicSituation p)
        {
            if (p == null || p.SituationExited) return;
            PicnicSituation.BeAtPicnic at = p.Child as PicnicSituation.BeAtPicnic;
            if (at == null) return;
            if (!ShortcutOn("firepitends")) { PatchCounters()[kSmeFire]++; return; }
            IPicnicObject pit = (IPicnicObject)sSmePitOf.GetValue(p);  // Exit clears it
            List<Sim> sims = (List<Sim>)sSmeAt.GetValue(at);
            if (sims != null) sims.RemoveAll(delegate(Sim s) { return s == null; });  // a Sim lost by a load would stop EA's clean-up halfway
            try { p.Exit(); }
            finally { if (pit != null && pit.Situation == p) pit.Situation = null; }
            PatchCounters()[kSmeFire + 1]++;
        }

        static void SmeLoaded(object sender, EventArgs e)
        {
            try
            {
                foreach (Situation s in new List<Situation>(Situation.sAllSituations))
                {
                    PicnicSituation p = s as PicnicSituation;
                    if (p != null && sSmeCaller.GetValue(p) == null) SmeEnded(p);  // the broadcaster is there as long as the gathering runs
                }
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSmeFire + 2]++; }
        }

        // ---- rockhungry ----

        public class SmeRockHook
        {
            public void LoopHook(StateMachineClient smc, InteractionInstance.LoopData data)
            {
                if (SmeRockOver(this, data.mLifeTime)) return;
                LoopOrig(smc, data);
            }
            public void LoopOrig(StateMachineClient smc, InteractionInstance.LoopData data) { }  // receives RockingChair.Rock.RockLoop
        }

        // The child is sleepy, cannot sleep because it is too hungry, and the time EA gives a child who does not sleep is over.
        static bool SmeRockOver(object order, float minutes)
        {
            try
            {
                RockingChair.Rock rock = order as RockingChair.Rock;
                if (rock == null || minutes < (float)rock.Target.Tuning.MaxTimeToRock) return false;
                Sim child = (Sim)sSmeChild.GetValue(order);
                if (child == null || child.HasBeenDestroyed || !child.Motives.IsSleepy() || !child.BuffManager.HasAnyElement(BuffNames.VeryHungry, BuffNames.Starving)
                    || child.InteractionQueue.HasInteractionOfType(SleepWhileBeingCarried.Singleton)) return false;
                if (!ShortcutOn("rockhungry")) { PatchCounters()[kSmeRock]++; return false; }
                rock.Actor.AddExitReason(ExitReason.Finished);
                PatchCounters()[kSmeRock + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSmeRock + 2]++; return false; }
        }

        // ---- coursefun ----

        public class SmeCoursePlanHook
        {
            public Route PlanHook(Route r, bool bReplan, ref bool success)
            {
                if (!bReplan) SmeCourseBegin(this);  // rider and horse are in step now
                return PlanOrig(r, bReplan, ref success);
            }
            public Route PlanOrig(Route r, bool bReplan, ref bool success) { return null; }  // receives HorseJump.RunJumpingCourse.DoPlan
        }

        public class SmeCourseRunHook
        {
            public bool RunHook()
            {
                bool done = false;
                try { done = RunOrig(); }
                finally { SmeCourseEnd(this, done); }  // also after a reset. EA's Cleanup ends them too, but it throws before that when a jump of the course was sold
                return done;
            }
            public bool RunOrig() { return false; }  // receives HorseJump.RunJumpingCourse.Run
        }

        static bool SmeCourseGains(object order) { return ((List<CommodityKind>)sSmeActive.GetValue(order)).Count > 0; }

        static void SmeCourseBegin(object order)
        {
            try
            {
                if (SmeCourseGains(order)) return;  // the next lap
                if (!ShortcutOn("coursefun")) { PatchCounters()[kSmeCourse]++; return; }
                ((InteractionInstance)order).BeginCommodityUpdates();
                PatchCounters()[kSmeCourse + 1]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSmeCourse + 2]++; }
        }

        static void SmeCourseEnd(object order, bool done)
        {
            try
            {
                if (!SmeCourseGains(order)) return;
                ((InteractionInstance)order).EndCommodityUpdates(done);
                if (order == sSmeRide) sSmeEnded = true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSmeCourse + 2]++; }
        }

        // ---- threeromances ----

        public class SmeWishHook
        {
            public static ActiveNodeBase.CheckResult CheckHook(ActiveDreamNode node)
            {
                ActiveNodeBase.CheckResult r = CheckOrig(node);
                return r == ActiveNodeBase.CheckResult.kBecomeActive && SmeWishTrue(node) ? ActiveNodeBase.CheckResult.kAutoSatisfy : r;
            }
            public static ActiveNodeBase.CheckResult CheckOrig(ActiveDreamNode node) { return ActiveNodeBase.CheckResult.kBecomeActive; }  // receives DreamsAndPromisesDelegateFunctions.DefaultCheckFunction
        }

        static bool SmeWishTrue(ActiveDreamNode node)
        {
            try
            {
                if (node == null || node.NodeInstance == null || node.NodeInstance.PrimitiveId != kSmeRomances || node.Owner == null) return false;
                int want = node.InputNumber, have = 0;
                foreach (Relationship r in Relationship.GetRelationships(node.Owner))
                {
                    if (r == null || !r.AreRomantic()) continue;
                    SimDescription other = r.GetOtherSimDescription(node.Owner.SimDescription);
                    if (other != null && (!other.IsDead || other.IsPlayableGhost)) have++;
                }
                if (want < 1 || have < want) return false;
                if (!ShortcutOn("threeromances")) { PatchCounters()[kSmeWish]++; return false; }
                PatchCounters()[kSmeWish + 1]++;
                return true;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kSmeWish + 2]++; return false; }
        }
    }
}
